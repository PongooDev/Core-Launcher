using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Core.Launcher;

/// <summary>
/// What somebody tells Corey to change ("give Bob 500 V-Bucks"): he reads what it is, says what it would be, and changes it
/// only when that is still so after the yes. Undo puts back only what nobody changed since.
/// </summary>
public sealed partial class BackendAdminActions
{
    private const string Settings = "/admin/api/settings";
    private const string Accounts = "/admin/api/accounts";
    private const string Shop = "/admin/api/shop";
    private const string News = "/admin/api/news";
    private const string BattlePass = "/admin/api/battlepass/overview";
    private const string Weeks = "/admin/api/battlepass/challenges";
    private const int MostChoices = 6;
    /// <summary>Core-Backend settings/store.js maxReward, and the panel's own most V-Bucks for an account.</summary>
    private const int MostReward = 100_000;
    private const int MostVbucks = 1_000_000_000;
    private const int MostNotice = 500;

    private static readonly string[] LockerWords = ["skin", "outfit", "emote", "dance", "pickaxe", "glider", "backbling", "bling", "wrap", "contrail", "spray", "umbrella"];

    public async Task<AdminOrder?> OrderAsync(string typed, CancellationToken cancel)
    {
        if (HostOrder.Parse(typed) is not { } order)
        {
            return null;
        }

        try
        {
            return order.Kind switch
            {
                HostOrderKind.Switch or HostOrderKind.Number => await SettingAsync(PanelSetting.Find(order.Target)!, order.Value, cancel),
                HostOrderKind.Rewards => await RewardsAsync(order, cancel),
                HostOrderKind.Shop => await ShopAsync(order.Value, cancel),
                HostOrderKind.Challenges => await WeeksAsync(order.Value, cancel),
                HostOrderKind.Regions => await RegionsAsync(order.Value, cancel),
                HostOrderKind.Notice => await NoticeAsync(order, cancel),
                HostOrderKind.Named => await NamedAsync(order, cancel),
                HostOrderKind.Item => await ItemAsync(order, cancel),
                HostOrderKind.Xp => new AdminOrder("The panel has no XP to hand out, only levels. Say it like this: set Bob's level to 50.", Page: "#/players"),
                _ => await OfAsync(order.Rest, (id, name, next) => PlayerAsync(order, id, name, next), cancel),
            };
        }
        catch (Exception exception) when (Expected(exception) || exception is KeyNotFoundException or NullReferenceException)
        {
            return order.Kind is HostOrderKind.Named or HostOrderKind.Item ? null
                : new AdminOrder($"I can't do that right now: {(exception is NullReferenceException ? "this backend answers differently than I know." : CoreyHelp.Private(exception.Message))} Nothing was changed.", Page: "#/dashboard");
        }
    }

    /// <summary>One value to change: read, named, changed after the yes, read back, and undone only while it is still what he set.</summary>
    /// <param name="Said">The start of the sentences: "Vivox voice chat is", then the value.</param>
    /// <param name="Read">The value in words, asked anew each time.</param>
    /// <param name="Undo">What puts it back, or null when nothing does.</param>
    private sealed record Step(string Said, string Label, string Old, string New, Func<CancellationToken, Task<string>> Read, string Path, JsonObject Body,
        (string Path, JsonObject Body)? Undo, string Counts, string Page, string Note = "");

    private AdminOrder Propose(Step step)
    {
        if (step.Old == step.New)
        {
            return new AdminOrder($"{Capital(step.Said)} {step.New} already.", Page: step.Page);
        }

        var note = step.Note.Length > 0 ? " " + step.Note : "";
        return new AdminOrder($"Right now: {step.Said} {step.Old}. After it: {step.New}.{note}{(step.Undo is null ? " I can't undo this one." : "")} Shall I?",
            new AdminChange(step.Label, cancel => RunAsync(step, cancel)), Page: step.Page);
    }

    private async Task<AdminResult> RunAsync(Step step, CancellationToken cancel)
    {
        try
        {
            var before = await step.Read(cancel);
            if (before != step.Old)
            {
                return new AdminResult(false, $"Hold on, that changed in the meantime: {step.Said} {before} now. I left it alone, ask me again.", null);
            }

            await SendAsync(HttpMethod.Post, step.Path, step.Body, cancel);
            var after = await step.Read(cancel);
            if (after != step.New)
            {
                return new AdminResult(false, $"The backend didn't take that as it was. {Capital(step.Said)} {after}. Have a look in the panel.", null);
            }

            return new AdminResult(true, $"Done. {Capital(step.Said)} {after}. {step.Counts}".TrimEnd(), step.Undo is not { } undo ? null : Undo(async () =>
            {
                var now = await step.Read(CancellationToken.None);
                if (now != step.New)
                {
                    return new AdminResult(false, $"It changed again since: {step.Said} {now} now. I left it alone.", null);
                }

                await SendAsync(HttpMethod.Post, undo.Path, undo.Body, CancellationToken.None);
                var back = await step.Read(CancellationToken.None);
                return new AdminResult(back == step.Old, back == step.Old ? $"Undone. {Capital(step.Said)} {back}." : $"That didn't go all the way back. {Capital(step.Said)} {back}.", null);
            }));
        }
        catch (Exception exception) when (Expected(exception) || exception is NullReferenceException)
        {
            return new AdminResult(false, $"That didn't work: {CoreyHelp.Private(exception.Message)} Have a look in the panel.", null);
        }
    }

    /// <summary>From 14.50 the game has no Vivox (Core-Backend src/vivox/service.js), so its switch does nothing there.</summary>
    private bool NoVivox => build() is { } picked && picked >= new Version(14, 50);

    private const string NoVoice = "That switch does nothing on the build you've picked: it's for the game's own voice chat, Vivox, and from 14.50 on the game has none. In a match Core has a voice chat of its own there. I left it alone.";

    private async Task<AdminOrder> SettingAsync(PanelSetting setting, string value, CancellationToken cancel)
    {
        if (setting.Id == "voice" && NoVivox)
        {
            return new AdminOrder(NoVoice, Page: setting.Page);
        }

        JsonNode next;
        string said;
        if (setting.IsSwitch)
        {
            (next, said) = (JsonValue.Create(On(value)), value);
        }
        else
        {
            if (!decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || number < setting.Least || number > setting.Most || (setting.Whole && number != decimal.Truncate(number)))
            {
                return new AdminOrder($"For {setting.Name} I need one number from {HostOrder.Plain(setting.Least)} to {HostOrder.Plain(setting.Most)}. Say it again with that?", Page: setting.Page);
            }

            (next, said) = (setting.Whole ? JsonValue.Create((int)number) : JsonValue.Create(number), HostOrder.Plain(number) + setting.Unit);
        }

        var now = await SendAsync(HttpMethod.Get, setting.Get, null, cancel);
        return Propose(new Step(setting.Name + (setting.Name.EndsWith("packs", StringComparison.Ordinal) || setting.Name.StartsWith("gifts", StringComparison.Ordinal) ? " are" : " is"),
            setting.IsSwitch ? $"Turn {said} {setting.Name}" : $"{Capital(setting.Name)}: {said}", setting.Read(now), said,
            async token => setting.Read(await SendAsync(HttpMethod.Get, setting.Get, null, token)),
            setting.Post, setting.Body(next), (setting.Post, setting.Body(setting.Node(now)?.DeepClone())), setting.Counts, setting.Page));
    }

    /// <summary>V-Bucks per elimination and per win, in the modes named or in all of them. The placements stay as they are.</summary>
    private async Task<AdminOrder> RewardsAsync(HostOrder order, CancellationToken cancel)
    {
        const string page = "#/matchmaking";
        var rewards = (await SendAsync(HttpMethod.Get, Matchmaking, null, cancel))["rewards"]!;
        var on = rewards["enabled"]!.GetValue<bool>();
        if (order.Target == "enabled")
        {
            return Propose(new Step("the V-Bucks rewards are", $"Turn {order.Value} V-Bucks rewards", on ? "on" : "off", order.Value,
                async token => Flag((await SendAsync(HttpMethod.Get, Matchmaking, null, token))["rewards"]!["enabled"]), SaveMatchmaking, Switched(On(order.Value)), (SaveMatchmaking, Switched(on)), NextMatch, page));
        }

        if (!int.TryParse(order.Value, out var amount) || amount > MostReward)
        {
            return new AdminOrder($"How many V-Bucks? One whole number from 0 to {MostReward}, please.", Page: page);
        }

        // A backend older than the LTMs' own amounts doesn't list them.
        var modes = HostOrder.RewardModes.Where(mode => order.Rest.Length == 0 || order.Rest.Split(',').Contains(mode.Id)).Where(mode => rewards["modes"]?[mode.Id] is not null).ToList();
        if (modes.Count == 0)
        {
            return new AdminOrder("This backend has no V-Bucks rewards for that mode.", Page: page);
        }

        string[] parts = order.Target == "both" ? ["perKill", "perWin"] : [order.Target];
        var (change, undo) = (new JsonObject(), new JsonObject());
        foreach (var (id, _, _) in modes)
        {
            change[id] = new JsonObject(parts.Select(part => KeyValuePair.Create(part, (JsonNode?)amount)));
            undo[id] = new JsonObject(parts.Select(part => KeyValuePair.Create(part, rewards["modes"]![id]![part]?.DeepClone())));
        }

        // Paying nothing needs no switch, and the switch would start the other amounts.
        var turnsOn = !on && amount > 0;
        var said = $"V-Bucks per {(parts.Length == 2 ? "elimination and win" : parts[0] == "perKill" ? "elimination" : "win")}";
        return Propose(new Step($"{said} are", $"{said}: {amount}", Amounts(rewards), Wanted(), async token => Amounts((await SendAsync(HttpMethod.Get, Matchmaking, null, token))["rewards"]!),
            SaveMatchmaking, Switched(on || turnsOn, change), (SaveMatchmaking, Switched(on, undo)), NextMatch, page,
            turnsOn ? "That also turns the rewards on, with whatever the other amounts are set to." : on ? "" : "The rewards as a whole are off."));

        string Wanted() => $"{string.Join(", ", modes.Select(mode => $"{mode.Name} {string.Join(" and ", parts.Select(_ => amount))}"))}{(on || turnsOn ? "" : " (rewards off)")}";

        string Amounts(JsonNode from) => $"{string.Join(", ", modes.Select(mode => $"{mode.Name} {string.Join(" and ", parts.Select(part => from["modes"]?[mode.Id]?[part]?.ToString() ?? "0"))}"))}{(from["enabled"]!.GetValue<bool>() ? "" : " (rewards off)")}";

        static JsonObject Switched(bool enabled, JsonObject? modes = null) => new() { ["rewards"] = modes is null ? new JsonObject { ["enabled"] = enabled } : new JsonObject { ["enabled"] = enabled, ["modes"] = modes } };
    }

    private async Task<AdminOrder> ShopAsync(string mode, CancellationToken cancel)
    {
        const string page = "#/shop";
        var now = await SendAsync(HttpMethod.Get, Shop, null, cancel);
        var old = now["mode"]!.ToString();
        if (mode == "random" && old == "random")
        {
            var mix = Mix(now);
            return new AdminOrder("Right now: the item shop is a random mix. After it: another random mix. Today's doesn't come back, I can't undo that. Shall I?", new AdminChange("Shuffle the item shop", async token =>
            {
                try
                {
                    await SendAsync(HttpMethod.Post, Shop + "/randomize", new JsonObject(), token);
                    return Mix(await SendAsync(HttpMethod.Get, Shop, null, token)) != mix ? new AdminResult(true, "Done. The shop has a new mix. Players see it when they open it again.", null) : new AdminResult(false, "The backend didn't take that. The shop is as it was.", null);
                }
                catch (Exception exception) when (Expected(exception))
                {
                    return new AdminResult(false, $"That didn't work: {CoreyHelp.Private(exception.Message)}", null);
                }
            }), Page: page);
        }

        // Shuffling only touches the mix, so the shop of before is one switch away.
        return Propose(new Step("the item shop is", $"Item shop: {Named(mode)}", Named(old), Named(mode), async token => Named((await SendAsync(HttpMethod.Get, Shop, null, token))["mode"]!.ToString()),
            mode == "random" ? Shop + "/randomize" : Shop, mode == "random" ? new JsonObject() : new JsonObject { ["mode"] = mode }, (Shop, new JsonObject { ["mode"] = old }), "Players see it when they open the shop again.", page,
            mode == "custom" ? "It sells what's in the Custom Shop Builder." : ""));

        static string Named(string mode) => mode switch { "random" => "a random mix", "custom" => "your own", _ => "what Epic sold that day" };

        static string Mix(JsonNode shop) => shop["currentShop"]?.ToJsonString() ?? "";
    }

    private async Task<AdminOrder> WeeksAsync(string asked, CancellationToken cancel)
    {
        const string page = "#/challenges";
        var season = int.TryParse(asked, out var typed) ? typed : build() is { Major: >= 2 } picked ? picked.Major : 0;
        if (season < 2)
        {
            return new AdminOrder("Which season? Say it like this: unlock all weeks in season 7.", Page: page);
        }

        var path = $"{BattlePass}?season={season}";
        var overview = await SendAsync(HttpMethod.Get, path, null, cancel);
        if (overview["season"]?.GetValue<int>() != season || overview["challenges"] is not { } plan)
        {
            return new AdminOrder($"Season {season} has no weekly challenges to unlock.", Page: page);
        }

        var undo = new JsonObject { ["season"] = season };
        foreach (var key in (string[])["mode", "startDate", "startTime", "intervalDays", "manualWeeks", "weeksAvailable"])
        {
            if (plan[key] is { } value && (key is not ("startDate" or "startTime") || plan["mode"]!.ToString() == "interval"))
            {
                undo[key] = value.DeepClone();
            }
        }

        return Propose(new Step($"the weekly challenges of {overview["seasonName"]} are", "Unlock all weeks", Open(plan), "all open", async token => Open((await SendAsync(HttpMethod.Get, path, null, token))["challenges"]!),
            Weeks, new JsonObject { ["season"] = season, ["allUnlocked"] = true }, (Weeks, undo), "Players get them at their next login.", page, "Undo locks the weeks again, but what a player got by then stays."));

        static string Open(JsonNode plan)
        {
            var weeks = plan["weeks"]!.AsArray();
            var open = weeks.Count(week => week!["unlocked"]!.GetValue<bool>());
            return open == weeks.Count && plan["mode"]!.ToString() == "manual" ? "all open" : $"{open} of {weeks.Count} open, {plan["mode"]!.ToString() switch { "original" => "on Epic's days", "interval" => "one every few days", _ => "opened by hand" }}";
        }
    }

    private async Task<AdminOrder> RegionsAsync(string codes, CancellationToken cancel)
    {
        var now = await SendAsync(HttpMethod.Get, Matchmaking, null, cancel);
        var known = now["regions"]!.AsArray().Select(region => region!["code"]!.ToString()).ToList();
        var wanted = new JsonArray([.. codes.Split(',', StringSplitOptions.RemoveEmptyEntries).Where(known.Contains).Select(code => (JsonNode)code)]);
        return Propose(new Step("the regions your servers take are", $"Server regions: {Text(wanted)}", Text(now["serverRegions"]), Text(wanted), async token => Text((await SendAsync(HttpMethod.Get, Matchmaking, null, token))["serverRegions"]),
            SaveMatchmaking, new JsonObject { ["serverRegions"] = wanted }, (SaveMatchmaking, new JsonObject { ["serverRegions"] = now["serverRegions"]!.DeepClone() }), NextMatch, "#/matchmaking"));

        static string Text(JsonNode? regions) => regions is JsonArray { Count: > 0 } list ? string.Join(", ", list.Select(code => code!.ToString()).Order(StringComparer.Ordinal)) : "all of them";
    }

    /// <summary>The lobby notice: a box with a text in the lobby.</summary>
    private async Task<AdminOrder> NoticeAsync(HostOrder order, CancellationToken cancel)
    {
        const string page = "#/news";
        if (order.Rest.Length > MostNotice)
        {
            return new AdminOrder($"That's too long for a box in the lobby. {MostNotice} letters are the most.", Page: page);
        }

        var old = (await SendAsync(HttpMethod.Get, News, null, cancel))["lobbyNotice"]!;
        var (title, body) = (old["title"]?.ToString() ?? "", old["body"]?.ToString() ?? "");
        var on = order.Value == "on";
        var next = Notice(on, on ? title.Length > 0 ? title : "News from the host" : title, on ? order.Rest : body);
        return Propose(new Step("the lobby notice is", on ? "Show it in the lobby" : "Turn off the lobby notice", Text(old), Text(next["lobbyNotice"]!), async token => Text((await SendAsync(HttpMethod.Get, News, null, token))["lobbyNotice"]!),
            News, next, (News, Notice(old["enabled"]?.GetValue<bool>() == true, title, body)), "Players see it when they come to the lobby.", page));

        static JsonObject Notice(bool enabled, string title, string body) => new() { ["lobbyNotice"] = new JsonObject { ["enabled"] = enabled, ["title"] = title, ["body"] = body } };

        static string Text(JsonNode notice) => notice["enabled"]?.GetValue<bool>() == true ? $"\"{notice["title"]}: {notice["body"]}\"" : "off";
    }

    /// <summary>A game mode or an event by name. Null when there is none: then it was a question for the answers.</summary>
    private async Task<AdminOrder?> NamedAsync(HostOrder order, CancellationToken cancel)
    {
        var now = await SendAsync(HttpMethod.Get, Matchmaking, null, cancel);
        var modes = Fitting(now["playlists"]!.AsArray(), mode => mode["name"]!.ToString().Split(" / "), order.Rest);
        var cards = new List<JsonNode>();
        if (modes.Count == 0 || order.Rest.Contains("event", StringComparison.OrdinalIgnoreCase))
        {
            var events = await SendAsync(HttpMethod.Get, Events, null, cancel);
            cards = Fitting(events["schedules"]!.AsArray().Where(card => card!["kind"]?.ToString() == "dated"), card => [card["name"]!.ToString()], order.Rest);
            // The same event of another season has a card of its own: the picked build's comes first.
            if (cards.Count > 1 && build() is { } picked && cards.Where(card => Has(card, picked)).ToList() is { Count: > 0 } here)
            {
                cards = here;
            }
        }

        var found = modes.Select(mode => (Label: mode["name"]!.ToString().Split(" / ")[0], Order: ModeOrder(now, mode, order.Value)))
            .Concat(cards.Select(card => (Label: $"{card["name"]} ({card["builds"]})", Order: EventOrder(card, order.Value)))).ToList();
        return found.Count switch
        {
            0 => null,
            1 => found[0].Order,
            <= MostChoices => new AdminOrder("Which one?", Choices: [.. found.Select(one => new AdminChoice(one.Label, _ => Task.FromResult(one.Order)))]),
            _ => new AdminOrder($"{found.Count} fit that. Say a bit more of the name?", Page: modes.Count > 0 ? "#/matchmaking" : "#/events"),
        };

        static bool Has(JsonNode card, Version build) => Regex.Matches(card["builds"]!.ToString(), @"\d+\.\d+").Select(match => Version.Parse(match.Value)).ToList() is { Count: > 0 } ends
            && build >= ends[0] && new Version(build.Major, build.Minor) <= ends[^1];
    }

    private AdminOrder ModeOrder(JsonNode now, JsonNode mode, string value)
    {
        var (id, name, old) = (mode["id"]!.ToString(), mode["name"]!.ToString().Split(" / ")[0], Flag(mode["enabled"]));
        if (old == value)
        {
            return new AdminOrder($"{name} is {old} already.{(old == "off" && Flag(now["ltms"]?["allGameModes"]) == "on" ? " But All game modes is on, so it's in the lobby anyway." : "")}", Page: "#/matchmaking");
        }

        var note = Flag(now["ltms"]?["allGameModes"]) == "on" ? " All game modes is on, so every mode is in the lobby until that's off." : Flag(now["ltms"]?["originalDates"]) == "on" ? " Original dates is on, so a mode only shows on Epic's days." : "";
        return new AdminOrder($"Right now: {name} is {old}. After it: {value}.{note} Shall I?", new AdminChange($"Turn {value} {name}", async cancel =>
        {
            try
            {
                return Read(await SendAsync(HttpMethod.Get, Matchmaking, null, cancel), "mode." + id) == old ? await DoAsync(new AdminAction($"mode.{id}={value}", ""), cancel)
                    : new AdminResult(false, $"Hold on, that changed in the meantime. {name} is {value} already.", null);
            }
            catch (Exception exception) when (Expected(exception))
            {
                return new AdminResult(false, $"That didn't work: {CoreyHelp.Private(exception.Message)}", null);
            }
        }), Page: "#/matchmaking");
    }

    private AdminOrder EventOrder(JsonNode card, string value)
    {
        const string page = "#/events";
        var (id, name, mode, off) = (card["id"]!.ToString(), card["name"]!.ToString(), card["mode"]?.ToString() ?? "off", Off(card));
        if (value == "off" && (mode == off || card["modes"]?.AsArray().Any(one => one!.ToString() == off) != true))
        {
            return new AdminOrder(mode == off ? $"{name} is off already." : $"{name} has no off, only the choices on its card in the panel.", Page: page);
        }

        var old = mode switch { "off" => "off", "before" => "waiting to happen", "dates" => "on Epic's dates", "custom" => "set to a time of its own", _ => "as the build ran it" };
        return new AdminOrder($"Right now: {name} is {old}. After it: {(value == "on" ? "it starts right away" : off == "before" ? "it hasn't happened yet" : "off")}. It's for {card["builds"]}. Shall I?",
            new AdminChange(value == "on" ? $"Start {name} now" : $"Turn off {name}", async cancel =>
            {
                try
                {
                    return (Card(await SendAsync(HttpMethod.Get, Events, null, cancel), id)["mode"]?.ToString() ?? "off") == mode ? await SetEventAsync(id, value == "on" ? "now" : "off", cancel)
                        : new AdminResult(false, "Hold on, somebody changed that event in the meantime. Ask me again.", null);
                }
                catch (Exception exception) when (Expected(exception) || exception is NullReferenceException)
                {
                    return new AdminResult(false, $"That didn't work: {CoreyHelp.Private(exception.Message)}", null);
                }
            }), Page: page);
    }

    /// <summary>The ones whose name was typed: the exact one alone, else all that share the typed words.</summary>
    private static List<JsonNode> Fitting(IEnumerable<JsonNode?> all, Func<JsonNode, IEnumerable<string>> names, string typed)
    {
        var asked = Plain(typed);
        var words = asked.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || asked.Length < 3)
        {
            return [];
        }

        var list = all.Select(one => one!).ToList();
        var exact = list.Where(one => names(one).Any(name => Plain(name) == asked)).ToList();
        if (exact.Count == 1)
        {
            return exact;
        }

        // A typo is only looked for when nothing has the words as typed: "Snowdown" is no "Showdown".
        var typedRight = With(0);
        return typedRight.Count > 0 ? typedRight : With(1);

        List<JsonNode> With(int slips) => [.. list.Where(one => names(one).Any(name =>
        {
            var parts = Plain(name).Split(' ');
            return words.All(word => parts.Any(part => part == word || (slips > 0 && word.Length >= 5 && part.Length >= 5 && HelpMatcher.Distance(word, part) <= slips)));
        }))];
    }

    private static string Plain(string text) => NoLetters().Replace(text.ToLowerInvariant().Replace("'", "").Replace("’", ""), " ").Trim();

    /// <summary>Finds the player a sentence names, asks when it could be several, and goes on with the one.</summary>
    private async Task<AdminOrder> OfAsync(string raw, Func<string, string, CancellationToken, Task<AdminOrder>> next, CancellationToken cancel)
    {
        if (Everybody().IsMatch(raw))
        {
            return new AdminOrder("One player at a time, please. Who first?", Page: "#/players");
        }

        var all = (await SendAsync(HttpMethod.Get, Accounts, null, cancel)).AsArray().Select(account => (Id: account!["id"]!.ToString(), Name: account["displayName"]!.ToString())).ToList();
        // The longest name typed: "Bob" isn't meant by "Bob Ross".
        var typed = all.Where(account => Regex.IsMatch(raw, $@"(?<!\w){Regex.Escape(account.Name)}(?:'?s)?(?!\w)", RegexOptions.IgnoreCase)).OrderByDescending(account => account.Name.Length).ToList();
        if (typed.Count == 0 && Me().IsMatch(raw))
        {
            var me = (player?.Invoke() ?? "").Split('@')[0].Trim();
            typed = [.. all.Where(account => string.Equals(account.Name, me, StringComparison.OrdinalIgnoreCase))];
            if (typed.Count == 0)
            {
                return new AdminOrder("You have no account on this backend yet. Start the game once, then ask me again.", Page: "#/players");
            }
        }

        if (typed.Count > 0)
        {
            typed = [.. typed.Where(account => account.Name.Length == typed[0].Name.Length)];
        }
        else
        {
            var part = (AtTheEnd().Match(raw) is { Success: true } end ? end : AtTheStart().Match(raw)).Groups["name"].Value;
            part = Regex.Replace(part, "['’]s?$", "");
            if (part.Length == 0 || NoName().IsMatch(part))
            {
                return new AdminOrder("For which player? Say it with the name, or with me for yourself.", Page: "#/players");
            }

            typed = part.Length < 2 ? [] : [.. all.Where(account => account.Name.Contains(part, StringComparison.OrdinalIgnoreCase))];
            if (typed.Count == 0)
            {
                return new AdminOrder($"I don't find a player called {part} on your backend.", Page: "#/players");
            }

            // A name that was only half typed is asked about, also when there is just one.
            return typed.Count > MostChoices ? new AdminOrder($"{typed.Count} players have {part} in their name. Which one exactly?", Page: "#/players") : Which();
        }

        return typed.Count == 1 ? await next(typed[0].Id, typed[0].Name, cancel) : Which();

        AdminOrder Which() => new("Which player do you mean?", Choices: [.. typed.Select(account => new AdminChoice(account.Name, token => GuardAsync(() => next(account.Id, account.Name, token))))]);
    }

    private static async Task<AdminOrder> GuardAsync(Func<Task<AdminOrder>> pick)
    {
        try
        {
            return await pick();
        }
        catch (Exception exception) when (Expected(exception) || exception is NullReferenceException)
        {
            return new AdminOrder($"That didn't work: {CoreyHelp.Private(exception.Message)} Nothing was changed.", Page: "#/players");
        }
    }

    private async Task<AdminOrder> PlayerAsync(HostOrder order, string id, string name, CancellationToken cancel)
    {
        const string page = "#/players";
        var path = $"{Accounts}/{Uri.EscapeDataString(id)}";
        var details = await SendAsync(HttpMethod.Get, path, null, cancel);
        if (order.Kind == HostOrderKind.Locker)
        {
            var locker = details["locker"]!;
            // Taking the full locker back also takes what an earlier one left, so then there is no way back.
            if (locker["granted"]?.GetValue<int>() != 0 && Held(locker) != "full")
            {
                return new AdminOrder($"{name} was given a full locker before, so I couldn't take this one back. The player's page has the button.", Page: page);
            }

            return Propose(new Step($"{name}'s locker is", $"Full locker for {name}", Held(locker), "full", async token => Held((await SendAsync(HttpMethod.Get, path, null, token))["locker"]!),
                path + "/locker/grant-all", new JsonObject(), (path + "/locker/remove-granted", new JsonObject()), "It's there after the next login.", page));
        }

        if (!long.TryParse(order.Value, out var asked))
        {
            return new AdminOrder("How many? One whole number, please.", Page: page);
        }

        var number = (int)Math.Min(asked, int.MaxValue / 2);
        if (order.Kind == HostOrderKind.Vbucks)
        {
            var old = Vbucks(details);
            var next = order.Target == "add" ? old + asked : asked;
            return next > MostVbucks ? new AdminOrder($"That's too many, even for me. {MostVbucks} is the most.", Page: page)
                : Propose(new Step($"{name}'s V-Bucks are", $"V-Bucks of {name}: {next}", old.ToString(CultureInfo.InvariantCulture), next.ToString(CultureInfo.InvariantCulture),
                    async token => Vbucks(await SendAsync(HttpMethod.Get, path, null, token)).ToString(CultureInfo.InvariantCulture),
                    path + "/currency", Balance(next), (path + "/currency", Balance(old)), "The game shows it after the next match or login.", page));
        }

        var commander = order.Kind == HostOrderKind.CommanderLevel;
        if (!commander && details["battleRoyale"] is null)
        {
            return new AdminOrder($"{name} hasn't played Battle Royale here yet, so there's no level to set.", Page: page);
        }

        var level = Level(details);
        var most = (commander ? details : details["battleRoyale"]!)["maxLevel"]!.GetValue<int>();
        var wanted = order.Target == "add" ? level + number : number;
        return wanted < 1 || wanted > most ? new AdminOrder($"{name} is on level {level}, and it goes from 1 to {most}. Which one?", Page: page)
            : Propose(new Step($"{name}'s {(commander ? "Save the World" : "season")} level is", $"Level of {name}: {wanted}", level.ToString(CultureInfo.InvariantCulture), wanted.ToString(CultureInfo.InvariantCulture),
                async token => Level(await SendAsync(HttpMethod.Get, path, null, token)).ToString(CultureInfo.InvariantCulture),
                path + (commander ? "/level" : "/battle-royale-level"), new JsonObject { ["level"] = wanted }, (path + (commander ? "/level" : "/battle-royale-level"), new JsonObject { ["level"] = level }), "It shows after the next match or login.", page,
                "Undo puts the level back, but not the XP towards the next one, and what the level gave stays."));

        int Level(JsonNode from) => (commander ? from : from["battleRoyale"]!)["level"]!.GetValue<int>();

        static long Vbucks(JsonNode from) => from["currencies"]!.AsArray().First(one => one!["key"]!.ToString() == "vbucks")!["quantity"]!.GetValue<long>();

        static JsonObject Balance(long quantity) => new() { ["key"] = "vbucks", ["quantity"] = quantity };

        static string Held(JsonNode locker) => locker["cosmetics"]!["owned"]!.GetValue<int>() >= locker["cosmetics"]!["total"]!.GetValue<int>() ? "full" : $"at {locker["cosmetics"]!["owned"]} of {locker["cosmetics"]!["total"]} things";
    }

    /// <summary>One locker thing by name. Null when it is none, and nobody said it was: "give me a scar" is a cheat command's.</summary>
    private async Task<AdminOrder?> ItemAsync(HostOrder order, CancellationToken cancel)
    {
        var said = LockerWords.Any(word => Regex.IsMatch(order.Rest, $@"\b{word}s?\b", RegexOptions.IgnoreCase));
        var typed = Regex.Match(order.Rest, @"^(?<item>.+?)\s+to\s+(?<who>.+)$", RegexOptions.IgnoreCase);
        var (reached, stranger) = (false, false);
        var found = await OfAsync("give " + order.Rest, async (id, name, token) =>
        {
            reached = true;
            var item = typed.Success ? typed.Groups["item"].Value : Regex.Replace(order.Rest, $@"^(?:{Regex.Escape(name)}|me|myself)\b", "", RegexOptions.IgnoreCase);
            item = Plain(Regex.Replace(item, $@"\b(?:the|an?|my|some|{string.Join('|', LockerWords.Select(word => word + "s?"))})\b", " ", RegexOptions.IgnoreCase));
            if (item.Length < 3)
            {
                stranger = !said;
                return new AdminOrder("Which one? Say its name.", Page: "#/players");
            }

            var path = $"{Accounts}/{Uri.EscapeDataString(id)}/cosmetics";
            var list = await SendAsync(HttpMethod.Get, $"{path}?limit=60&search={Uri.EscapeDataString(item)}", null, token);
            // The picked build's own list, so nobody is given a skin that build can't show.
            var own = build() is { } picked ? list["builds"]!.AsArray().LastOrDefault(one => one!["version"]?.ToString() == $"{picked.Major}.{picked.Minor:00}")?["build"]?.ToString() : null;
            if (own is not null && own != list["build"]!.ToString())
            {
                list = await SendAsync(HttpMethod.Get, $"{path}?limit=60&build={own}&search={Uri.EscapeDataString(item)}", null, token);
            }

            var fits = Fitting(list["items"]!.AsArray(), one => [one["name"]!.ToString()], item);
            var exact = fits.Any(one => Plain(one["name"]!.ToString()) == item);
            if (!said && !exact)
            {
                stranger = true;
                return new AdminOrder("");
            }

            var where = list["version"]!.ToString();
            return fits.Count == 0 ? new AdminOrder($"{where} has nothing in the locker called {item}.", Page: "#/players")
                : fits.Count == 1 ? Give(fits[0])
                : fits.Count > MostChoices ? new AdminOrder($"{fits.Count} things have that in their name. Which one exactly?", Page: "#/players")
                : new AdminOrder("Which one?", Choices: [.. fits.Select(one => new AdminChoice($"{one["name"]} ({one["type"]})", _ => Task.FromResult(Give(one))))]);

            AdminOrder Give(JsonNode one)
            {
                var (template, version, called) = (one["templateId"]!.ToString(), list["build"]!.ToString(), $"{one["name"]} ({one["type"]})");
                var body = new JsonObject { ["build"] = version, ["templateIds"] = new JsonArray(template) };
                return Propose(new Step($"{called} in {name}'s locker is", $"Give {name} {one["name"]}", Owned(one), "there", async cancelled =>
                    Owned((await SendAsync(HttpMethod.Get, $"{path}?limit=60&build={version}&search={Uri.EscapeDataString(template)}", null, cancelled))["items"]!.AsArray().FirstOrDefault(held => held!["templateId"]!.ToString() == template)),
                    path + "/grant", body, (path + "/remove", (JsonObject)body.DeepClone()), "It's in the locker after the next login.", "#/players"));
            }
        }, cancel);
        // No player and no locker word either: not for the panel.
        return stranger || (!said && !reached) ? null : found;

        static string Owned(JsonNode? one) => one?["owned"]?.GetValue<bool>() == true ? "there" : "not there";
    }

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NoLetters();

    [GeneratedRegex(@"\b(?:everyone|everybody|all (?:the )?players|all of us|them all)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Everybody();

    [GeneratedRegex(@"\b(?:me|my|mine|myself|gimme)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Me();

    [GeneratedRegex(@"\b(?:to|of|for)\s+(?<name>[^\d\s]\S*)(?:\s+to\s+\d+)?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex AtTheEnd();

    [GeneratedRegex(@"^\w+\s+(?<name>[^\d\s]\S*)")]
    private static partial Regex AtTheStart();

    /// <summary>What follows "give" or "set" when no name was typed.</summary>
    [GeneratedRegex(@"^(?:the|an?|to|some|all|every|full|v-?bucks?|vbux|vbuck|lvl|levels?|season|account|commander|stw|him|her|them|it|skin|locker)$", RegexOptions.IgnoreCase)]
    private static partial Regex NoName();
}
