using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using Core.Launcher.Hosting.Backend;

namespace Core.Launcher.Tests;

/// <summary>What Corey changes in the admin panel, against a made-up backend.</summary>
public sealed class BackendAdminActionsTests
{
    private readonly FakePanel _panel = new();

    [Theory]
    [InlineData("turn on bots")]
    [InlineData("make the bots harder")]
    [InlineData("change the warmup to 45 seconds")]
    [InlineData("start the live event")]
    [InlineData("turn on solid gold")]
    public async Task AskingChangesNothing(string question)
    {
        var answer = await Corey().AskAsync(question, CancellationToken.None);
        Assert.Contains(answer.Actions, action => action.Reply is not null);
        Assert.Contains("Right now: ", answer.Text);
        Assert.Empty(_panel.Writes);
    }

    [Fact]
    public async Task TurnsOnBotsReadsItBackAndUndoesIt()
    {
        var answer = await Corey().AskAsync("turn on bots", CancellationToken.None);
        var done = await Click(answer, "Turn on bots");
        Assert.Contains("Force player AIs is on, Bot count is 99.", done.Text);
        Assert.Contains("next match", done.Text);
        Assert.True(_panel.Bots["forcePlayerAIs"]!.GetValue<bool>());

        var undone = await Click(done, "Undo");
        Assert.Contains("Force player AIs is off, Bot count is 0.", undone.Text);
        Assert.False(_panel.Bots["forcePlayerAIs"]!.GetValue<bool>());
        Assert.Equal(0, _panel.Bots["count"]!.GetValue<int>());
    }

    [Fact]
    public async Task TakesTheNumberFromTheQuestion()
    {
        var done = await Click(await Corey().AskAsync("set the warmup to 45 seconds", CancellationToken.None), "Warmup: 45 seconds");
        Assert.Contains("The warmup is 45 seconds.", done.Text);
        await Click(done, "Undo");
        Assert.Null(_panel.Timing["warmupSeconds"]);

        done = await Click(await Corey().AskAsync("custom mmr 1900 for bots", CancellationToken.None), "Bot skill: MMR 1900");
        Assert.Contains("your own MMR, 1900", done.Text);
        Assert.Equal("Undone. Bot skill is Automatic.", (await Click(done, "Undo")).Text);
        Assert.Equal("auto", _panel.Bots["skill"]!.ToString());
        Assert.Equal(1600, _panel.Bots["mmr"]!.GetValue<int>());
    }

    [Fact]
    public async Task TurnsOnTheModeThatWasNamed()
    {
        await Click(await Corey().AskAsync("turn on solid gold", CancellationToken.None), "Turn on Solid Gold");
        Assert.True(_panel.Playlists[1]!["enabled"]!.GetValue<bool>());
        Assert.False(_panel.Playlists[0]!["enabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task StartsTheBuildsEventAndPutsItBackAsItWas()
    {
        var done = await Click(await Corey().AskAsync("start the live event", CancellationToken.None), "Start it in 5 minutes");
        Assert.StartsWith("Done. It starts at", done.Text);
        Assert.Equal("custom", _panel.Event["mode"]!.ToString());
        Assert.Contains("Undone", (await Click(done, "Undo")).Text);
        Assert.Equal("dates", _panel.Event["mode"]!.ToString());
        Assert.Empty(_panel.Event["schedule"]!.AsArray());
    }

    [Fact]
    public async Task AnEventWithoutOffGoesBackToBeforeIt()
    {
        _panel.EventModes = ["before", "dates", "custom"];
        var done = await Click(await Corey().AskAsync("start the live event", CancellationToken.None), "Back to before the event");
        Assert.Equal("Done. The event hasn't happened yet.", done.Text);
        Assert.Equal("before", _panel.Event["mode"]!.ToString());
    }

    [Fact]
    public async Task TheBattleRoyaleIslandsServerOffersThePanelsSwitch()
    {
        var asked = 0;
        Func<bool> Say(bool answer) => () => { ++asked; return answer; };
        var actions = new BackendAdminActions(new HttpClient(_panel), () => BackendEndpoint.Local(5790), () => new Version(14, 60));

        // A no changes nothing.
        Assert.Null(await MainViewModel.UnreleasedIslandsAsync(actions, Say(false), CancellationToken.None));
        Assert.Empty(_panel.Writes);

        var result = await MainViewModel.UnreleasedIslandsAsync(actions, Say(true), CancellationToken.None);
        Assert.True(result!.Done);
        Assert.StartsWith("Done. Unreleased Creative Islands is on.", result.Now);
        Assert.True(_panel.Settings["unreleasedIslands"]!.GetValue<bool>());
        Assert.Equal(2, asked);

        // It is on already, or the backend is a friend's or not running: no question.
        Assert.Null(await MainViewModel.UnreleasedIslandsAsync(actions, Say(true), CancellationToken.None));
        Assert.Null(await MainViewModel.UnreleasedIslandsAsync(new BackendAdminActions(new HttpClient(_panel), () => null, () => new Version(14, 60)), Say(true), CancellationToken.None));
        Assert.Equal(2, asked);
        Assert.Single(_panel.Writes);
    }

    [Fact]
    public async Task ARefusalIsSaidAndHasNoUndo()
    {
        var answer = await Corey().AskAsync("turn on bots", CancellationToken.None);
        _panel.Refuse = "Not today, http://127.0.0.1:5790/x";
        var done = await Click(answer, "Turn on bots");
        Assert.StartsWith("That didn't work: Not today", done.Text);
        Assert.DoesNotContain("127.0.0.1", done.Text);
        Assert.Empty(done.Actions);
    }

    [Fact]
    public async Task NothingToChangeOnAFriendsBackendOrWithoutOne()
    {
        var actions = new BackendAdminActions(new HttpClient(_panel), () => null, () => new Version(14, 60));
        Assert.Empty(await actions.OffersAsync(["bots", "event.galactusEvent1460"], "", CancellationToken.None));
        Assert.False((await actions.DoAsync(new AdminAction("bots=on", ""), CancellationToken.None)).Done);
        Assert.DoesNotContain((await Corey(own: false).AskAsync("turn on bots", CancellationToken.None)).Actions, action => action.Reply is not null);
        Assert.Empty(_panel.Requests);
    }

    [Fact]
    public async Task EverySettingOfTheFileIsOneHeCanRead()
    {
        var data = HelpData.Load();
        var settings = data.Answers.SelectMany(entry => entry.Do ?? []).Where(name => name.StartsWith("change:", StringComparison.Ordinal)).Select(name => name[7..]).Distinct().ToList();
        Assert.NotEmpty(settings);
        // 14.40 is the last build with the game's own voice chat.
        var actions = new BackendAdminActions(new HttpClient(_panel), () => BackendEndpoint.Local(5790), () => new Version(14, 40));
        foreach (var setting in settings)
        {
            Assert.NotEmpty(await actions.OffersAsync([setting], "solid gold", CancellationToken.None));
        }
    }

    [Theory]
    [InlineData("ban bob")]
    [InlineData("give me vbucks")]
    [InlineData("reset my password")]
    [InlineData("make my friend admin")]
    [InlineData("delete core")]
    public async Task LeavesTheSeriousThingsToThePanel(string question) =>
        Assert.DoesNotContain((await Corey().AskAsync(question, CancellationToken.None)).Actions, action => action.Label.StartsWith("Turn", StringComparison.Ordinal) || action.Label.Contains(": ", StringComparison.Ordinal) && !action.Label.StartsWith("Admin panel", StringComparison.Ordinal));

    /// <summary>
    /// Every change and every live event against a running Core-Backend: made, read back and undone, from the backend's own
    /// settings and from changed ones. Needs one that is only for this, with a data folder of its own: its port in
    /// CORE_PANEL_TEST_PORT, 5711 to 5799. The answers go to CORE_PANEL_TEST_LOG when that names a file.
    /// </summary>
    [Fact]
    public async Task EveryChangeWorksOnARealBackend()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("CORE_PANEL_TEST_PORT"), out var port))
        {
            Assert.Skip("Set CORE_PANEL_TEST_PORT to a throwaway Core-Backend's port to run this");
        }

        Assert.InRange(port, 5711, 5799);
        var cancel = TestContext.Current.CancellationToken;
        using var http = BackendAdminActions.CreateHttpClient();
        var own = BackendEndpoint.Local(port);
        var actions = new BackendAdminActions(http, () => own, () => new Version(14, 40));
        var data = HelpData.Load();
        var log = new List<string>();
        var wrong = new List<string>();
        var settings = data.Answers.SelectMany(entry => entry.Do ?? []).Where(name => name.StartsWith("change:", StringComparison.Ordinal)).Select(name => name[7..])
            .Concat(data.Events.Where(live => live.Change).Select(live => $"event.{live.Id}")).Distinct().ToList();
        foreach (var round in (string[])["as it comes", "changed before"])
        {
            if (round == "changed before")
            {
                await PostAsync("/admin/api/matchmaking/config", """{"bots":{"forcePlayerAIs":true,"count":30,"fillPlayerTeams":true,"skill":"custom","mmr":900},"timing":{"warmupSeconds":77,"gatherSeconds":20,"lateJoin":true},"allGameModes":true,"ltmOriginalDates":true}""");
                foreach (var live in data.Events.Where(live => live.Change))
                {
                    await PostAsync("/admin/api/events/schedule", new JsonObject { ["event"] = live.Id, ["mode"] = "custom", ["startAt"] = DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-ddTHH:mm:ss.fffZ") }.ToJsonString());
                }
            }

            foreach (var setting in settings)
            {
                var offers = await actions.OffersAsync([setting], setting switch { "mode" => "solid gold", "warmup" => "45", _ => "" }, cancel);
                offers = [.. offers, .. setting == "skill" ? await actions.OffersAsync(["skill"], "mmr 1900", cancel) : []];
                if (offers.Count == 0)
                {
                    wrong.Add($"{round}: {setting} offers nothing");
                }

                foreach (var offer in offers.DistinctBy(offer => offer.Id))
                {
                    var before = await StateAsync();
                    var done = await actions.DoAsync(offer, cancel);
                    var after = await StateAsync();
                    var undone = done.Undo is { Reply: { } undo } ? await undo() : null;
                    var back = await StateAsync();
                    log.Add($"{round} | {offer.Label} | {offer.Now} | {done.Now} | {undone?.Text}");
                    if (!done.Done || after == before || back != before)
                    {
                        wrong.Add($"{round}: {offer.Id}: {(done.Done ? after == before ? "changed nothing" : "undo left something" : "not done")}: {done.Now} {undone?.Text}");
                    }
                }
            }
        }

        if (Environment.GetEnvironmentVariable("CORE_PANEL_TEST_LOG") is { Length: > 0 } file)
        {
            await File.WriteAllLinesAsync(file, log.Concat(wrong.Select(line => "WRONG " + line)), cancel);
        }

        Assert.Empty(wrong);

        async Task PostAsync(string path, string body)
        {
            using var response = await http.PostAsync(own.Url + path, new StringContent(body, Encoding.UTF8, "application/json"), cancel);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(cancel));
        }

        // Everything the two pages save, not only what was changed: an undo mustn't touch the rest either.
        async Task<string> StateAsync()
        {
            var matchmaking = JsonNode.Parse(await http.GetStringAsync(own.Url + "/admin/api/matchmaking/overview", cancel))!;
            var events = JsonNode.Parse(await http.GetStringAsync(own.Url + "/admin/api/events/overview", cancel))!;
            var plain = await http.GetStringAsync(own.Url + "/admin/api/settings", cancel);
            return string.Join("\n", plain, matchmaking["bots"]!.ToJsonString(), matchmaking["timing"]!.ToJsonString(), matchmaking["modes"]!.ToJsonString(),
                matchmaking["ltms"]!["allGameModes"]!.ToJsonString(), matchmaking["ltms"]!["originalDates"]!.ToJsonString(), events["eventsConfig"]!.ToJsonString());
        }
    }

    private static Task<HelpAnswer> Click(HelpAnswer answer, string label) => answer.Actions.Single(action => action.Label == label).Reply!();

    private BackendAdminActions Actions() => new(new HttpClient(_panel), () => BackendEndpoint.Local(5790), () => new Version(14, 60));

    private CoreyHelp Corey(bool own = true) => new(new CoreyHelpTests.State { OwnBackend = own }, Actions(), new CoreyHelpTests.Doors());

    private sealed class FakePanel : HttpMessageHandler
    {
        private readonly JsonObject _matchmaking = JsonNode.Parse("""
            {"playlists":[{"id":"fiftyFifty","name":"50v50","enabled":false},{"id":"solidGold","name":"Solid Gold","enabled":false}],
             "timing":{"gatherSeconds":10,"warmupSeconds":null,"lateJoin":false},
             "bots":{"forcePlayerAIs":false,"count":0,"fillPlayerTeams":false,"skill":"auto","mmr":1600},
             "ltms":{"allGameModes":false,"originalDates":false,"list":[]}}
            """)!.AsObject();

        public JsonObject Event { get; private set; } = new() { ["mode"] = "dates", ["schedule"] = new JsonArray() };

        public string[] EventModes { get; set; } = ["off", "dates", "custom"];

        public JsonObject Bots => _matchmaking["bots"]!.AsObject();

        public JsonObject Timing => _matchmaking["timing"]!.AsObject();

        public JsonArray Playlists => _matchmaking["playlists"]!.AsArray();

        public JsonObject Settings { get; } = new() { ["vivoxVoice"] = true, ["gifting"] = true, ["unreleasedIslands"] = false };

        public string? Refuse { get; set; }

        public List<string> Requests { get; } = [];

        public List<string> Writes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add(path);
            Assert.Equal("127.0.0.1", request.RequestUri.Host);
            if (request.Method == HttpMethod.Post)
            {
                Writes.Add(path);
                if (Refuse is not null)
                {
                    return Answer(HttpStatusCode.BadRequest, new JsonObject { ["errorMessage"] = Refuse });
                }

                Assert.Equal("application/json", request.Content!.Headers.ContentType!.MediaType);
                Write(path, JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken))!.AsObject());
            }

            if (path == "/admin/api/settings")
            {
                return Answer(HttpStatusCode.OK, Settings);
            }

            return Answer(HttpStatusCode.OK, path.StartsWith("/admin/api/matchmaking/", StringComparison.Ordinal) ? _matchmaking : new JsonObject
            {
                ["schedules"] = new JsonArray(new JsonObject { ["id"] = "galactusEvent1460", ["mode"] = Event["mode"]!.ToString(), ["modes"] = new JsonArray(EventModes.Select(mode => (JsonNode)mode).ToArray()), ["startAt"] = Event["schedule"]!.AsArray().FirstOrDefault()?.ToString() }),
                ["eventsConfig"] = new JsonObject { ["mode"] = "auto", ["datedFlags"] = new JsonObject { ["galactusEvent1460"] = Event.DeepClone() } },
            });
        }

        /// <summary>As settings/store.js and admin/eventschedules.js of Core-Backend take them.</summary>
        private void Write(string path, JsonObject body)
        {
            switch (path)
            {
                case "/admin/api/matchmaking/config":
                    Merge(Bots, body["bots"]);
                    Merge(Timing, body["timing"]);
                    foreach (var (id, on) in body["modes"]?.AsObject() ?? [])
                    {
                        Playlists.First(mode => mode!["id"]!.ToString() == id)!["enabled"] = on!.DeepClone();
                    }

                    break;
                case "/admin/api/settings":
                    Merge(Settings, body);
                    break;
                case "/admin/api/events/schedule":
                    Assert.Equal("galactusEvent1460", body["event"]!.ToString());
                    Event = new JsonObject { ["mode"] = body["mode"]!.ToString(), ["schedule"] = new JsonArray(body["startAt"]?.ToString()) };
                    break;
                case "/admin/api/events/config":
                    var change = body["datedFlags"]!["galactusEvent1460"]!;
                    Event = new JsonObject { ["mode"] = change["mode"]!.ToString(), ["schedule"] = change["schedule"]?.DeepClone() ?? new JsonArray() };
                    break;
                default:
                    Assert.Fail(path);
                    break;
            }
        }

        private static void Merge(JsonObject into, JsonNode? change)
        {
            foreach (var (key, value) in change?.AsObject() ?? [])
            {
                into[key] = value?.DeepClone();
            }
        }

        private static HttpResponseMessage Answer(HttpStatusCode status, JsonNode body) =>
            new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
    }
}
