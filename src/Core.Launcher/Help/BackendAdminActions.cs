using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Core.Launcher.Hosting.Backend;

namespace Core.Launcher;

/// <summary>
/// The simple panel settings Corey can change, over the admin API that answers this PC only. Every change reads the setting
/// back and can be undone. Bans, admins, passwords, resets and addresses aren't here on purpose: for those he opens the
/// panel. What somebody tells him to do in words is in BackendAdminActions.Orders.cs.
/// </summary>
/// <param name="own">The launcher's own running backend, or null: then there is nothing to change.</param>
/// <param name="player">Who "me" is.</param>
public sealed partial class BackendAdminActions(HttpClient http, Func<BackendEndpoint?> own, Func<Version?> build, Func<string>? player = null) : IAdminActions
{
    /// <summary>As <see cref="BackendRemoteAdmin"/>'s, with room for the overviews' long lists.</summary>
    public static HttpClient CreateHttpClient() => new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(10),
        MaxResponseContentBufferSize = 16 * 1024 * 1024,
    };

    private const string Matchmaking = "/admin/api/matchmaking/overview";
    private const string SaveMatchmaking = "/admin/api/matchmaking/config";
    private const string Events = "/admin/api/events/overview";
    private const string SaveEvents = "/admin/api/events/config";
    private const string ScheduleEvent = "/admin/api/events/schedule";
    private const string NextMatch = "Counts from the next match.";
    private const int EventLeadMinutes = 5;

    private static readonly (string Id, string Name)[] Skills = [("auto", "Automatic"), ("hard", "Hard"), ("veryHard", "Very hard"), ("epic", "As Epic")];

    public async Task<IReadOnlyList<AdminAction>> OffersAsync(IReadOnlyList<string> settings, string question, CancellationToken cancel)
    {
        if (own() is null)
        {
            return [];
        }

        try
        {
            var offers = new List<AdminAction>();
            JsonNode? matchmaking = null, events = null;
            foreach (var setting in settings)
            {
                if (setting.StartsWith("event.", StringComparison.Ordinal))
                {
                    events ??= await SendAsync(HttpMethod.Get, Events, null, cancel);
                    offers.AddRange(EventOffers(events, setting[6..]));
                }
                else if (PanelSetting.Find(setting) is { IsSwitch: true } one)
                {
                    if (setting == "voice" && NoVivox)
                    {
                        continue;
                    }

                    var on = one.Read(await SendAsync(HttpMethod.Get, one.Get, null, cancel));
                    offers.Add(new($"{setting}={(on == "on" ? "off" : "on")}", $"Turn {(on == "on" ? "off" : "on")} {one.Name}", $"{Capital(one.Name)} is {on}."));
                }
                else
                {
                    matchmaking ??= await SendAsync(HttpMethod.Get, Matchmaking, null, cancel);
                    offers.AddRange(Offers(matchmaking, setting, question.ToLowerInvariant()));
                }
            }

            return offers;
        }
        catch (Exception exception) when (Expected(exception))
        {
            // The steps still stand without the buttons.
            return [];
        }
    }

    public async Task<AdminResult> DoAsync(AdminAction action, CancellationToken cancel)
    {
        try
        {
            var (setting, value) = action.Id.Split('=', 2) is [var left, var right] ? (left, right) : (action.Id, "");
            if (PanelSetting.Find(setting) is { } one)
            {
                var order = await SettingAsync(one, value, cancel);
                return order.Change is { } change ? await change.DoAsync(cancel) : new AdminResult(false, order.Text, null);
            }

            return setting.StartsWith("event.", StringComparison.Ordinal)
                ? await SetEventAsync(setting[6..], value, cancel)
                : await SetAsync(setting, value, cancel);
        }
        catch (Exception exception) when (Expected(exception))
        {
            return new AdminResult(false, $"That didn't work: {CoreyHelp.Private(exception.Message)} Nothing to undo.", null);
        }
    }

    private static bool Expected(Exception exception) =>
        exception is HttpRequestException or IOException or JsonException or RemoteAdminException or InvalidOperationException or FormatException or TaskCanceledException;

    /// <summary>What would change something, from what the setting is now.</summary>
    private IEnumerable<AdminAction> Offers(JsonNode now, string setting, string question)
    {
        var current = Read(now, setting);
        var state = Say(now, setting, current);
        var number = Number().Match(question) is { Success: true } match && int.TryParse(match.Value, out var typed) ? typed : (int?)null;
        switch (setting)
        {
            // On builds up to 10.40 Force player AIs with a count of 0 gives no bots, so turning them on brings some along.
            case "bots":
                yield return On(current) && Count(now) > 0
                    ? new("bots=off", "Turn off extra bots", state)
                    : new("bots=on", "Turn on bots", state);
                break;
            case "count":
                foreach (var count in Pick(number, 0, 100, 30, 60, 99).Where(count => count.ToString() != current))
                {
                    yield return new($"count={count}", $"Bot count: {count}", state);
                }

                break;
            case "skill":
                foreach (var (id, name) in Skills.Where(skill => skill.Id != current))
                {
                    yield return new($"skill={id}", $"Bot skill: {name}", state);
                }

                if (number is >= 0 and <= 2200 && build() is { Major: >= 11 })
                {
                    yield return new($"mmr={number}", $"Bot skill: MMR {number}", state);
                }

                break;
            case "warmup":
                foreach (var seconds in Pick(number, 10, 1800, 30, 60).Where(seconds => seconds.ToString() != current))
                {
                    yield return new($"warmup={seconds}", $"Warmup: {seconds} seconds", state);
                }

                if (current.Length > 0)
                {
                    yield return new("warmup=", "Warmup: the game's own", state);
                }

                break;
            case "gather":
                foreach (var seconds in Pick(number, 0, 300, 0, 10).Where(seconds => seconds.ToString() != current))
                {
                    yield return new($"gather={seconds}", $"Wait {seconds} seconds", state);
                }

                break;
            // One mode by its name in the question; none named, none offered.
            case "mode":
                if (Named(now, question) is { } mode)
                {
                    var on = mode["enabled"]!.GetValue<bool>();
                    yield return new($"mode.{mode["id"]}={(on ? "off" : "on")}", $"Turn {(on ? "off" : "on")} {Name(now, $"mode.{mode["id"]}")}", Say(now, $"mode.{mode["id"]}", on ? "on" : "off"));
                }

                break;
            default:
                var next = On(current) ? "off" : "on";
                // Off only lifts "all on": the modes' own switches count again.
                yield return new($"{setting}={next}", setting == "modes" && next == "off" ? "Let each mode follow its switch" : $"Turn {next} {Name(now, setting)}", state);
                break;
        }

        static IEnumerable<int> Pick(int? asked, int least, int most, params int[] usual) => asked is { } one && one >= least && one <= most ? [one] : usual;
    }

    private static JsonNode? Named(JsonNode now, string question) => now["playlists"]!.AsArray()
        .Where(mode => mode!["name"]!.ToString().ToLowerInvariant().Split(" / ").Any(name => name.Length > 3 && question.Contains(name)))
        .MaxBy(mode => mode!["name"]!.ToString().Length);

    private async Task<AdminResult> SetAsync(string setting, string value, CancellationToken cancel)
    {
        var before = await SendAsync(HttpMethod.Get, Matchmaking, null, cancel);
        var undo = Change(before, setting, Read(before, setting));
        if (setting == "bots")
        {
            undo = new JsonObject { ["bots"] = new JsonObject { ["forcePlayerAIs"] = On(Read(before, "bots")), ["count"] = Count(before) } };
        }
        else if (setting == "mmr")
        {
            undo = new JsonObject { ["bots"] = new JsonObject { ["skill"] = Read(before, "skill"), ["mmr"] = before["bots"]!["mmr"]!.DeepClone() } };
        }

        return await SaveAsync(setting, Change(before, setting, value), undo, value, cancel);
    }

    private async Task<AdminResult> SaveAsync(string setting, JsonObject change, JsonObject? undo, string? value, CancellationToken cancel)
    {
        await SendAsync(HttpMethod.Post, SaveMatchmaking, change, cancel);
        var after = await SendAsync(HttpMethod.Get, Matchmaking, null, cancel);
        var kept = Read(after, setting);
        if (value is not null && kept != value)
        {
            return new AdminResult(false, $"The backend didn't take that. {Say(after, setting, kept)}", null);
        }

        return undo is null ? new AdminResult(true, $"Undone. {Say(after, setting, kept)}", null)
            // Undoing an own MMR goes back to the skill that was set.
            : new AdminResult(true, $"Done. {Say(after, setting, kept)} {NextMatch}", Undo(async () => await SaveAsync(setting == "mmr" ? "skill" : setting, undo, null, null, CancellationToken.None)));
    }

    private static string Read(JsonNode now, string setting) => setting switch
    {
        "bots" => Flag(now["bots"]!["forcePlayerAIs"]),
        "count" => Count(now).ToString(),
        "skill" => now["bots"]!["skill"]!.ToString(),
        "mmr" => now["bots"]!["mmr"]!.ToString(),
        "fill" => Flag(now["bots"]!["fillPlayerTeams"]),
        "warmup" => now["timing"]!["warmupSeconds"]?.ToString() ?? "",
        "gather" => now["timing"]!["gatherSeconds"]!.ToString(),
        "late" => Flag(now["timing"]!["lateJoin"]),
        "modes" => Flag(now["ltms"]!["allGameModes"]),
        "dates" => Flag(now["ltms"]!["originalDates"]),
        _ when setting.StartsWith("mode.", StringComparison.Ordinal) => Flag(Mode(now, setting[5..])["enabled"]),
        "mode" => "",
        _ => throw new FormatException($"There's no setting {setting}."),
    };

    private static JsonObject Change(JsonNode now, string setting, string value) => setting switch
    {
        "bots" => new() { ["bots"] = On(value) && Count(now) == 0 ? new JsonObject { ["forcePlayerAIs"] = true, ["count"] = 99 } : new JsonObject { ["forcePlayerAIs"] = On(value) } },
        "count" => new() { ["bots"] = new JsonObject { ["count"] = int.Parse(value) } },
        "skill" => new() { ["bots"] = new JsonObject { ["skill"] = value } },
        "mmr" => new() { ["bots"] = new JsonObject { ["skill"] = "custom", ["mmr"] = int.Parse(value) } },
        "fill" => new() { ["bots"] = new JsonObject { ["fillPlayerTeams"] = On(value) } },
        "warmup" => new() { ["timing"] = new JsonObject { ["warmupSeconds"] = value.Length == 0 ? null : int.Parse(value) } },
        "gather" => new() { ["timing"] = new JsonObject { ["gatherSeconds"] = int.Parse(value) } },
        "late" => new() { ["timing"] = new JsonObject { ["lateJoin"] = On(value) } },
        "modes" => new() { ["allGameModes"] = On(value) },
        "dates" => new() { ["ltmOriginalDates"] = On(value) },
        _ when setting.StartsWith("mode.", StringComparison.Ordinal) => new() { ["modes"] = new JsonObject { [setting[5..]] = On(value) } },
        _ => throw new FormatException($"There's no setting {setting}."),
    };

    private static string Say(JsonNode now, string setting, string value) => setting switch
    {
        "bots" => $"Force player AIs is {value}, Bot count is {Count(now)}.",
        "count" => $"Bot count is {value}{(On(Read(now, "bots")) ? "" : ", but Force player AIs is off")}.",
        "skill" => $"Bot skill is {(Skills.FirstOrDefault(skill => skill.Id == value).Name ?? $"your own MMR, {now["bots"]!["mmr"]}")}.",
        "mmr" => $"Bot skill is your own MMR, {value}.",
        "warmup" => value.Length == 0 ? "The warmup is as long as the game wants." : $"The warmup is {value} seconds.",
        "gather" => value == "0" ? "A match doesn't wait for more players." : $"A match waits {value} seconds for more players.",
        "modes" => On(value) ? "Every game mode is on." : "Each game mode follows its own switch.",
        "mode" => "",
        _ => $"{Name(now, setting)} is {value}.",
    };

    private static string Name(JsonNode now, string setting) => setting switch
    {
        "fill" => "Fill players' teams with bots",
        "late" => "Late joining",
        "modes" => "every game mode",
        "dates" => "Original dates",
        _ => Mode(now, setting[5..])["name"]!.ToString().Split(" / ")[0],
    };

    private static JsonNode Mode(JsonNode now, string id) => now["playlists"]!.AsArray().First(mode => mode!["id"]!.ToString() == id)!;

    private static int Count(JsonNode now) => now["bots"]!["count"]!.GetValue<int>();

    private static string Flag(JsonNode? value) => value?.GetValue<bool>() == true ? "on" : "off";

    private static bool On(string value) => value == "on";

    private static IEnumerable<AdminAction> EventOffers(JsonNode overview, string id)
    {
        var card = Card(overview, id);
        var mode = card["mode"]?.ToString() ?? "off";
        var now = mode switch { "off" => "It's off.", "before" => "It hasn't happened yet.", "dates" => "It runs on Epic's dates.", _ => "It has a time set." };
        yield return new($"event.{id}=start", $"Start it in {EventLeadMinutes} minutes", now);
        if (mode != Off(card))
        {
            yield return new($"event.{id}=off", Off(card) == "before" ? "Back to before the event" : "Turn it off", now);
        }
    }

    private static JsonNode Card(JsonNode overview, string id) => overview["schedules"]!.AsArray().First(card => card!["id"]!.ToString() == id)!;

    /// <summary>The card's mode without the event: the Ice Storm has "before" in place of "off".</summary>
    private static string Off(JsonNode card) => card["modes"] is JsonArray modes && modes.All(mode => mode?.ToString() != "off") ? "before" : "off";

    private async Task<AdminResult> SetEventAsync(string id, string value, CancellationToken cancel)
    {
        var before = await SendAsync(HttpMethod.Get, Events, null, cancel);
        var config = before["eventsConfig"]!;
        if (config["mode"]?.ToString() == "off")
        {
            return new AdminResult(false, "All events are switched off on the panel's Events page. Set that to Automatic first.", null);
        }

        // What the event was set to, to put back as it was. The backend keeps a time that isn't sent, so none is sent as null.
        var old = (id == "rocket" ? config["rocketLaunch"] : config["datedFlags"]?[id])?.DeepClone() as JsonObject ?? new JsonObject { ["mode"] = "off" };
        if (id == "rocket")
        {
            old["at"] = old["at"]?.DeepClone();
        }
        else if (old["schedule"] is not JsonArray { Count: > 0 })
        {
            old["schedule"] = null;
        }

        var undo = id == "rocket" ? new JsonObject { ["rocketLaunch"] = old } : new JsonObject { ["datedFlags"] = new JsonObject { [id] = old } };
        var at = DateTime.UtcNow.AddMinutes(EventLeadMinutes);
        var start = value is "start" or "now";
        var off = Off(Card(before, id));
        // The Ice King's own "soon" is the same five minutes, with the build-up its storm wants.
        var change = new JsonObject { ["event"] = id, ["mode"] = value == "now" ? "now" : !start ? off : id == "iceKing" ? "soon" : "custom" };
        if (value == "start" && id != "iceKing")
        {
            change["startAt"] = at.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        }

        await SendAsync(HttpMethod.Post, ScheduleEvent, change, cancel);
        var card = Card(await SendAsync(HttpMethod.Get, Events, null, cancel), id);
        var mode = card["mode"]?.ToString() ?? "";
        var starts = DateTimeOffset.TryParse(card["startAt"]?.ToString(), out var time) ? time.UtcDateTime : (DateTime?)null;
        if (value == "now" ? mode != "custom" : start ? mode != "custom" || starts is not { } set || Math.Abs((set - at).TotalMinutes) > 1 : mode != off)
        {
            return new AdminResult(false, "The backend didn't take that. Have a look at the panel's Events page.", null);
        }

        return new AdminResult(true, value == "now" ? "Done. It's on. Restart the game to see it." : start ? $"Done. It starts at {at.ToLocalTime():t}. Get in there." : off == "before" ? "Done. The event hasn't happened yet." : "Done. It's off.", Undo(async () =>
        {
            await SendAsync(HttpMethod.Post, SaveEvents, undo, CancellationToken.None);
            var back = Card(await SendAsync(HttpMethod.Get, Events, null, CancellationToken.None), id)["mode"]?.ToString();
            return back == old["mode"]?.ToString()
                ? new AdminResult(true, "Undone. The event is set as it was.", null)
                : new AdminResult(false, "The backend didn't take that. Have a look at the panel's Events page.", null);
        }));
    }

    private static HelpAction Undo(Func<Task<AdminResult>> back) => new("Undo", () => Task.CompletedTask, async () =>
    {
        try
        {
            return new HelpAnswer((await back()).Now, []);
        }
        catch (Exception exception) when (Expected(exception))
        {
            return new HelpAnswer($"Couldn't undo it: {CoreyHelp.Private(exception.Message)}", []);
        }
    });

    /// <summary>The backend is asked again each time: it may have stopped, or the player went to a friend's.</summary>
    private async Task<JsonNode> SendAsync(HttpMethod method, string path, JsonObject? body, CancellationToken cancel)
    {
        var backend = own() ?? throw new RemoteAdminException("your own backend isn't running.");
        using var request = new HttpRequestMessage(method, backend.Url + path);
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await http.SendAsync(request, cancel);
        var text = await response.Content.ReadAsStringAsync(cancel);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new RemoteAdminException("the panel doesn't let me in without a login. Open it and change it there.");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new RemoteAdminException(Message(text) ?? $"the backend answered HTTP {(int)response.StatusCode}.");
        }

        return JsonNode.Parse(text) ?? throw new JsonException();
    }

    private static string? Message(string body)
    {
        try
        {
            return (JsonNode.Parse(body) as JsonObject)?["errorMessage"]?.ToString();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"(?<![\d.])\d{1,4}(?![\d.])")]
    private static partial Regex Number();
}
