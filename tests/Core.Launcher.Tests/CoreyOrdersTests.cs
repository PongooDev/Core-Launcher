using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using Core.Launcher.Hosting.Backend;
using State = Core.Launcher.Tests.CoreyHelpTests.State;

namespace Core.Launcher.Tests;

/// <summary>What somebody tells Corey to do in the admin panel: said first, done after a yes, undone when it still can be.</summary>
public sealed class CoreyOrdersTests
{
    private readonly Panel _panel = new();

    [Theory]
    [InlineData("give Bob 500 vbucks", "Bob's V-Bucks are 200. After it: 700")]
    [InlineData("hey corey can u give 1,000 v-bucks to bob pls", "Bob's V-Bucks are 200. After it: 1200")]
    [InlineData("gimme 5k vbucks", "Player's V-Bucks are 50. After it: 5050")]
    [InlineData("set bobs vbucks to 0", "Bob's V-Bucks are 200. After it: 0")]
    [InlineData("set my level to 50", "Player's season level is 3. After it: 50")]
    [InlineData("give bob 10 levels", "Bob's season level is 7. After it: 17")]
    [InlineData("set vbucks per win to 100 in ltms", "V-Bucks per win are LTMs 0 (rewards off). After it: LTMs 100. That also turns the rewards on")]
    [InlineData("give 50 vbucks per kill", "Solo 5, Duos 0, Squads 0, 50v50 0, LTMs 0 (rewards off)")]
    [InlineData("turn off voice chat", "Vivox voice chat is on. After it: off")]
    [InlineData("disable gifting", "gifting is on. After it: off")]
    [InlineData("double xp", "XP from matches is 1x. After it: 2x")]
    [InlineData("set the xp multiplier to 1.5", "XP from matches is 1x. After it: 1.5x")]
    [InlineData("shuffle the shop", "the item shop is what Epic sold that day. After it: a random mix")]
    [InlineData("make the shop reset at 6 pm", "the hour the shop changes (UTC) is 0:00. After it: 18:00")]
    [InlineData("unlock all weeks", "2 of 10 open, on Epic's days. After it: all open")]
    [InlineData("only eu servers", "the regions your servers take are all of them. After it: EU")]
    [InlineData("announce: servers restart at 8", "the lobby notice is off. After it: \"News from the host: servers restart at 8\"")]
    [InlineData("tell everyone that i go to bed", "i go to bed")]
    [InlineData("turn on solid gold", "Solid Gold is off. After it: on")]
    [InlineData("turn on snowdown", "Operation: Snowdown (Battle Royale) is on Epic's dates. After it: it starts right away")]
    [InlineData("give me the renegade raider skin", "Renegade Raider (Outfit) in Player's locker is not there. After it: there")]
    [InlineData("give renegade raider to bob", "Renegade Raider (Outfit) in Bob's locker is not there. After it: there")]
    [InlineData("give bob the full locker", "Bob's locker is at 5 of 900 things. After it: full")]
    [InlineData("set bot health to 50", "the bots' health is 100. After it: 50")]
    public async Task SaysTheOldAndTheNewAndWaits(string order, string part)
    {
        var answer = await Corey().AskAsync(order, CancellationToken.None);
        Assert.StartsWith("Right now: ", answer.Text);
        Assert.Contains(part, answer.Text);
        Assert.EndsWith("Shall I?", answer.Text);
        Assert.False(answer.Check);
        Assert.Contains(answer.Actions, action => action.Label == "Leave it");
        Assert.Empty(_panel.Writes);
    }

    [Theory]
    [InlineData("give Bob 500 vbucks")]
    [InlineData("set my level to 50")]
    [InlineData("give 50 vbucks per kill and win in solo and ltms")]
    [InlineData("turn off voice chat")]
    [InlineData("double xp")]
    [InlineData("shuffle the shop")]
    [InlineData("make the shop reset at 6 pm")]
    [InlineData("unlock all weeks")]
    [InlineData("only eu servers")]
    [InlineData("announce: servers restart at 8")]
    [InlineData("give me the renegade raider skin")]
    [InlineData("turn on solid gold")]
    [InlineData("turn on snowdown")]
    public async Task AYesDoesItAndUndoPutsItBack(string order)
    {
        var corey = Corey();
        var before = _panel.ToString();
        await corey.AskAsync(order, CancellationToken.None);
        Assert.Equal(before, _panel.ToString());
        var done = await corey.AskAsync("yes pls", CancellationToken.None);
        Assert.StartsWith("Done. ", done.Text);
        Assert.NotEqual(before, _panel.ToString());
        var undone = await done.Actions.Single(action => action.Label == "Undo").Reply!();
        Assert.StartsWith("Undone. ", undone.Text);
        Assert.Equal(before, _panel.ToString());
    }

    [Theory]
    [InlineData("no")]
    [InlineData("nah leave it")]
    [InlineData("how do i open the console")]
    public async Task WithoutAYesNothingHappens(string next)
    {
        var corey = Corey();
        await corey.AskAsync("give Bob 500 vbucks", CancellationToken.None);
        await corey.AskAsync(next, CancellationToken.None);
        await corey.AskAsync("yes", CancellationToken.None);
        Assert.Empty(_panel.Writes);
    }

    [Fact]
    public async Task WhatChangedInTheMeantimeIsLeftAlone()
    {
        var corey = Corey();
        await corey.AskAsync("give Bob 500 vbucks", CancellationToken.None);
        _panel.Vbucks["bob"] = 900;
        Assert.StartsWith("Hold on", (await corey.AskAsync("yes", CancellationToken.None)).Text);
        Assert.Empty(_panel.Writes);

        await corey.AskAsync("give Bob 100 vbucks", CancellationToken.None);
        var done = await corey.AskAsync("do it", CancellationToken.None);
        _panel.Vbucks["bob"] = 300;
        Assert.Contains("I left it alone", (await done.Actions[0].Reply!()).Text);
        Assert.Equal(300, _panel.Vbucks["bob"]);
    }

    [Fact]
    public async Task AsksWhichOne()
    {
        var answer = await Corey().AskAsync("give ann 500 vbucks", CancellationToken.None);
        Assert.Equal(["Anna", "Annika"], answer.Actions.Where(action => action.Reply is not null).Select(action => action.Label));
        Assert.Contains("Annika's V-Bucks are 0. After it: 500", (await answer.Actions[1].Reply!()).Text);

        answer = await Corey().AskAsync("turn on food fight", CancellationToken.None);
        Assert.Equal("Which one?", answer.Text);
        Assert.Contains("Food Fight Deep Fried is off", (await answer.Actions[1].Reply!()).Text);
        Assert.Empty(_panel.Writes);
    }

    [Theory]
    [InlineData("give zed 500 vbucks", "don't find a player called zed")]
    [InlineData("give everyone 500 vbucks", "One player at a time")]
    [InlineData("give bob -5 vbucks", "One whole number")]
    [InlineData("give bob 5 000 vbucks", "One whole number")]
    [InlineData("give bob 2000000000 vbucks", "too many")]
    [InlineData("set my level to 9999", "from 1 to 100")]
    [InlineData("set bot health to 500", "from 1 to 100")]
    [InlineData("set xp to 50x", "from 0.1 to 10")]
    [InlineData("give bob 5000 xp", "no XP to hand out")]
    [InlineData("enable gifting", "is on already")]
    public async Task ChecksNumbersAndNames(string order, string part)
    {
        var answer = await Corey().AskAsync(order, CancellationToken.None);
        Assert.Contains(part, answer.Text);
        Assert.DoesNotContain(answer.Actions, action => action.Label == "Leave it");
        Assert.Empty(_panel.Writes);
    }

    [Theory]
    [InlineData("ban bob")]
    [InlineData("kick anna")]
    [InlineData("delete bobs account")]
    [InlineData("reset bobs level")]
    [InlineData("take away 500 vbucks from bob")]
    [InlineData("set bobs password to 1234")]
    [InlineData("make bob admin")]
    [InlineData("turn on remote access")]
    [InlineData("add my friends ip to the trusted hosts")]
    [InlineData("turn on password authentication")]
    [InlineData("turn off account registration")]
    public async Task LeavesTheSeriousThingsToTheHost(string order)
    {
        var corey = Corey();
        var answer = await corey.AskAsync(order, CancellationToken.None);
        Assert.DoesNotContain(answer.Actions, action => action.Label is "Leave it");
        await corey.AskAsync("yes", CancellationToken.None);
        Assert.Empty(_panel.Writes);
    }

    [Theory]
    [InlineData("how do i give bob 500 vbucks")]
    [InlineData("can i set the xp multiplier to 2")]
    [InlineData("give me a scar")]
    [InlineData("give me ammo")]
    [InlineData("start the quiz")]
    public async Task AQuestionIsNoOrder(string question)
    {
        var answer = await Corey().AskAsync(question, CancellationToken.None);
        Assert.DoesNotContain("Shall I?", answer.Text);
        Assert.Empty(_panel.Writes);
    }

    [Fact]
    public async Task NeverOnAFriendsBackendNorWithoutALogin()
    {
        Assert.Contains("up to the host", (await Corey(own: false).AskAsync("give bob 500 vbucks", CancellationToken.None)).Text);
        Assert.Empty(_panel.Requests);
        _panel.Closed = true;
        var answer = await Corey().AskAsync("give bob 500 vbucks", CancellationToken.None);
        Assert.Contains("without a login", answer.Text);
        Assert.Contains("Nothing was changed", answer.Text);
    }

    [Fact]
    public async Task TheVoiceSwitchIsNotOfferedWhereTheGameHasNoVivox()
    {
        var answer = await Corey(build: new Version(14, 50)).AskAsync("turn on voice chat", CancellationToken.None);
        Assert.Contains("does nothing on the build", answer.Text);
        Assert.DoesNotContain(answer.Actions, action => action.Reply is not null);
        answer = await Corey(build: new Version(15, 20)).AskAsync("does voice chat work", CancellationToken.None);
        Assert.Contains("no voice chat of its own", answer.Text);
        Assert.DoesNotContain(answer.Actions, action => action.Label.Contains("Vivox", StringComparison.Ordinal));
        Assert.Contains(((await Corey().AskAsync("does voice chat work", CancellationToken.None)).Actions), action => action.Label == "Turn off Vivox voice chat");
    }

    /// <summary>
    /// The orders against a running Core-Backend of the test's own: CORE_PANEL_TEST_PORT, as in
    /// <see cref="BackendAdminActionsTests"/>. It needs a player called CoreyTest who has played Battle Royale.
    /// </summary>
    [Fact]
    public async Task EveryOrderWorksOnARealBackend()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("CORE_PANEL_TEST_PORT"), out var port))
        {
            Assert.Skip("Set CORE_PANEL_TEST_PORT to a throwaway Core-Backend's port to run this");
        }

        Assert.InRange(port, 5711, 5799);
        using var http = BackendAdminActions.CreateHttpClient();
        var log = new List<string>();
        var wrong = new List<string>();
        foreach (var (order, version) in ((string, string)[])[("give CoreyTest 500 vbucks", "14.40"), ("set coreytest's vbucks to 12", "14.40"), ("set CoreyTests level to 20", "14.40"), ("give CoreyTest the renegade raider skin", "14.40"),
            ("give 50 vbucks per kill", "14.40"), ("100 vbucks per win in ltms", "14.40"), ("turn on vbucks rewards", "14.40"), ("turn off voice chat", "14.40"), ("disable gifting", "14.40"), ("allow gifting yourself", "14.40"),
            ("allow battle pass gifting", "14.40"), ("set gifts per day to 7", "14.40"), ("turn off vbucks packs", "14.40"), ("turn off supercharged xp", "14.40"), ("double xp", "14.40"), ("turn off region fallback", "14.40"), ("set bot health to 50", "14.40"),
            ("set bot shield to 50", "14.40"), ("set bot fight chance to 60", "14.40"), ("set the structure limit to 5000", "14.40"), ("shuffle the shop", "14.40"), ("switch to the custom shop", "14.40"), ("make the shop reset at 6 pm", "14.40"),
            ("unlock all weeks", "7.40"), ("unlock all weeks", "14.40"), ("only eu and na east servers", "14.40"), ("announce: servers restart at 8", "14.40"), ("turn on solid gold", "14.40"), ("turn on snowdown", "15.10"), ("turn on wakanda forever", "15.10"),
            ("give CoreyTest the full locker", "14.40")])
        {
            var build = Version.Parse(version);
            var actions = new BackendAdminActions(http, () => BackendEndpoint.Local(port), () => build, () => "CoreyTest");
            var corey = new CoreyHelp(new State { BuildVersion = build, Build = "Fortnite " + version }, actions, new CoreyHelpTests.Doors());
            var asked = await corey.AskAsync(order, CancellationToken.None);
            if (asked.Text == "Which one?")
            {
                // Two things of that name: the first button, as a player would.
                log.Add($"{order} | {asked.Text} | {string.Join(", ", asked.Actions.Select(action => action.Label))}");
                asked = await asked.Actions[0].Reply!();
            }

            var done = await corey.AskAsync("yes", CancellationToken.None);
            var undone = done.Actions.FirstOrDefault(action => action.Label == "Undo") is { Reply: { } undo } ? await undo() : null;
            log.Add($"{order} | {asked.Text} | {done.Text} | {undone?.Text}");
            if (!asked.Text.StartsWith("Right now", StringComparison.Ordinal) || !done.Text.StartsWith("Done", StringComparison.Ordinal) || undone?.Text.StartsWith("Undone", StringComparison.Ordinal) != true)
            {
                wrong.Add(log[^1]);
            }
        }

        // A second shuffle says before the yes that nothing puts it back. A granted skin stays when the full locker goes.
        var once = new CoreyHelp(new State { BuildVersion = new Version(14, 40), Build = "Fortnite 14.40" },
            new BackendAdminActions(http, () => BackendEndpoint.Local(port), () => new Version(14, 40), () => "CoreyTest"), new CoreyHelpTests.Doors());
        foreach (var (first, second, undoes) in ((string, string, bool)[])[("shuffle the shop", "shuffle the shop", false), ("give CoreyTest the renegade raider skin", "give CoreyTest the full locker", true)])
        {
            await once.AskAsync(first, CancellationToken.None);
            await once.AskAsync("yes", CancellationToken.None);
            var asked = await once.AskAsync(second, CancellationToken.None);
            var done = await once.AskAsync("yes", CancellationToken.None);
            var undone = done.Actions.FirstOrDefault(action => action.Label == "Undo") is { Reply: { } undo } ? await undo() : null;
            log.Add($"{second}, again | {asked.Text} | {done.Text} | {undone?.Text}");
            if (asked.Text.Contains("I can't undo", StringComparison.Ordinal) == undoes || !done.Text.StartsWith("Done", StringComparison.Ordinal) || undone?.Text.StartsWith("Undone", StringComparison.Ordinal) != (undoes ? true : null))
            {
                wrong.Add(log[^1]);
            }
        }

        if (Environment.GetEnvironmentVariable("CORE_PANEL_TEST_LOG") is { Length: > 0 } file)
        {
            await File.WriteAllLinesAsync(file + ".orders", log, TestContext.Current.CancellationToken);
        }

        Assert.Empty(wrong);
    }

    private CoreyHelp Corey(bool own = true, Version? build = null) => new(new State { OwnBackend = own, BuildVersion = build ?? new Version(14, 40), Build = "Fortnite 14.40" },
        new BackendAdminActions(new HttpClient(_panel), () => BackendEndpoint.Local(5790), () => build ?? new Version(14, 40), () => "Player"), new CoreyHelpTests.Doors());

    /// <summary>Takes the changes as Core-Backend's admin/routes.js does.</summary>
    internal sealed class Panel : HttpMessageHandler
    {
        private readonly JsonObject _settings = JsonNode.Parse("""{"vivoxVoice":true,"gifting":true,"giftingDailyLimit":"epic","structureLimit":null,"superchargedXp":{"enabled":true}}""")!.AsObject();
        private readonly JsonObject _matchmaking = JsonNode.Parse("""
            {"playlists":[{"id":"solidGold","name":"Solid Gold","enabled":false},{"id":"foodFight","name":"Food Fight Classic","enabled":false},{"id":"deepFried","name":"Food Fight Deep Fried","enabled":false}],
             "regions":[{"code":"NAE"},{"code":"EU"}],"serverRegions":[],"timing":{"gatherSeconds":10,"warmupSeconds":null,"lateJoin":false,"regionFallback":true},
             "bots":{"forcePlayerAIs":false,"count":0,"fillPlayerTeams":false,"skill":"auto","mmr":1600,"startingHealth":100,"startingShield":0,"botFightChance":30},
             "rewards":{"enabled":false,"modes":{"solo":{"perKill":5,"perWin":0},"duos":{"perKill":0,"perWin":0},"squads":{"perKill":0,"perWin":0},"fiftyFifty":{"perKill":0,"perWin":0},"ltms":{"perKill":0,"perWin":0}}},
             "ltms":{"allGameModes":false,"originalDates":false}}
            """)!.AsObject();
        private readonly JsonObject _shop = JsonNode.Parse("""{"mode":"fnbr","rotationHour":0,"currentShop":{}}""")!.AsObject();
        private readonly HashSet<string> _owned = [];
        private readonly Dictionary<string, int> _levels = new() { ["me"] = 3, ["bob"] = 7, ["anna"] = 1, ["annika"] = 1 };
        private string _notice = """{"enabled":false,"title":"","body":""}""";
        private string _weeks = "original";
        private decimal _xp = 1;
        private string _event = """{"mode":"dates"}""";

        public Dictionary<string, long> Vbucks { get; } = new() { ["me"] = 50, ["bob"] = 200, ["anna"] = 0, ["annika"] = 0 };

        public bool Closed { get; set; }

        public List<string> Requests { get; } = [];

        public List<string> Writes { get; } = [];

        public override string ToString() => string.Join('\n', _settings.ToJsonString(), _matchmaking.ToJsonString(), _shop.ToJsonString(), string.Join(',', _owned), string.Join(',', _levels), string.Join(',', Vbucks), _notice, _weeks, _xp, _event);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath["/admin/api/".Length..];
            Requests.Add(path);
            if (Closed)
            {
                return new(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") };
            }

            var parts = path.Split('/');
            var body = request.Method == HttpMethod.Post ? JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject() : null;
            if (body is not null)
            {
                Writes.Add(path);
            }

            JsonNode answer = parts switch
            {
                ["settings"] => Merged(_settings, body),
                ["matchmaking", "overview"] => _matchmaking,
                ["matchmaking", "config"] => Matchmaking(body!),
                ["shop"] => Merged(_shop, body),
                ["shop", "randomize"] => Merged(_shop, new JsonObject { ["mode"] = "random" }),
                ["news"] => News(body),
                ["battlepass", "overview"] => BattlePass(),
                ["battlepass", "config"] => Xp(body!),
                ["battlepass", "challenges"] => Weeks(body!),
                ["events", "overview"] => Events(),
                ["events", "schedule"] => Event(new JsonObject { ["mode"] = body!["mode"]!.ToString() == "now" ? "custom" : body["mode"]!.ToString() }),
                ["events", "config"] => Event(new JsonObject { ["mode"] = body!["datedFlags"]!["operationSnowdown1510"]!["mode"]!.ToString() }),
                ["accounts"] => new JsonArray(new JsonObject { ["id"] = "me", ["displayName"] = "Player" }, new JsonObject { ["id"] = "bob", ["displayName"] = "Bob" }, new JsonObject { ["id"] = "anna", ["displayName"] = "Anna" }, new JsonObject { ["id"] = "annika", ["displayName"] = "Annika" }),
                ["accounts", var id, .. var rest] => Account(id, string.Join('/', rest), body),
                _ => throw new InvalidOperationException(path),
            };
            return new(HttpStatusCode.OK) { Content = new StringContent(answer.ToJsonString(), Encoding.UTF8, "application/json") };
        }

        private static JsonObject Merged(JsonObject into, JsonNode? change)
        {
            foreach (var (key, value) in change?.AsObject() ?? [])
            {
                into[key] = into[key] is JsonObject inner && value is JsonObject ? Merged(inner, value).DeepClone() : value?.DeepClone();
            }

            return into;
        }

        private JsonNode Matchmaking(JsonObject body)
        {
            foreach (var (id, on) in body["modes"]?.AsObject() ?? [])
            {
                _matchmaking["playlists"]!.AsArray().First(mode => mode!["id"]!.ToString() == id)!["enabled"] = on!.DeepClone();
            }

            body.Remove("modes");
            return Merged(_matchmaking, body);
        }

        private JsonObject News(JsonObject? body)
        {
            _notice = body?["lobbyNotice"]!.ToJsonString() ?? _notice;
            return new() { ["lobbyNotice"] = JsonNode.Parse(_notice) };
        }

        private JsonObject Xp(JsonObject body)
        {
            _xp = body["xpMultiplier"]!.GetValue<decimal>();
            return [];
        }

        private JsonObject Weeks(JsonObject body)
        {
            _weeks = body["allUnlocked"]?.GetValue<bool>() == true ? "manual" : body["mode"]!.ToString();
            return [];
        }

        private JsonObject BattlePass() => new()
        {
            ["season"] = 14, ["seasonName"] = "Chapter 2 Season 4", ["config"] = new JsonObject { ["xpMultiplier"] = _xp },
            ["challenges"] = new JsonObject { ["mode"] = _weeks, ["manualWeeks"] = 0, ["weeksAvailable"] = 10, ["weeks"] = new JsonArray([.. Enumerable.Range(1, 10).Select(week => (JsonNode)new JsonObject { ["unlocked"] = week <= 2 || _weeks == "manual" })]) },
        };

        private JsonObject Event(JsonObject set)
        {
            _event = set.ToJsonString();
            return [];
        }

        private JsonObject Events() => new()
        {
            ["schedules"] = new JsonArray(new JsonObject { ["id"] = "operationSnowdown1510", ["kind"] = "dated", ["name"] = "Operation: Snowdown (Battle Royale)", ["builds"] = "15.10", ["mode"] = JsonNode.Parse(_event)!["mode"]!.ToString(), ["modes"] = new JsonArray("off", "dates", "custom") }),
            ["eventsConfig"] = new JsonObject { ["mode"] = "auto", ["datedFlags"] = new JsonObject { ["operationSnowdown1510"] = JsonNode.Parse(_event) } },
        };

        private JsonNode Account(string id, string route, JsonObject? body)
        {
            switch (route)
            {
                case "currency":
                    Assert.Equal("vbucks", body!["key"]!.ToString());
                    Vbucks[id] = body["quantity"]!.GetValue<long>();
                    break;
                case "battle-royale-level":
                    _levels[id] = body!["level"]!.GetValue<int>();
                    break;
                case "cosmetics/grant":
                    _owned.Add(id + body!["templateIds"]![0]);
                    break;
                case "cosmetics/remove":
                    _owned.Remove(id + body!["templateIds"]![0]);
                    break;
                case "cosmetics":
                    return new JsonObject
                    {
                        ["build"] = "14550713", ["version"] = "14.40", ["builds"] = new JsonArray(new JsonObject { ["build"] = "14550713", ["version"] = "14.40" }),
                        ["items"] = new JsonArray(new JsonObject { ["templateId"] = "AthenaCharacter:cid_028", ["name"] = "Renegade Raider", ["type"] = "Outfit", ["owned"] = _owned.Contains(id + "AthenaCharacter:cid_028") }),
                    };
                case "":
                    break;
                default:
                    throw new InvalidOperationException(route);
            }

            return new JsonObject
            {
                ["currencies"] = new JsonArray(new JsonObject { ["key"] = "vbucks", ["quantity"] = Vbucks[id] }),
                ["level"] = 1, ["maxLevel"] = 131, ["battleRoyale"] = new JsonObject { ["level"] = _levels[id], ["maxLevel"] = 100 },
                ["locker"] = new JsonObject { ["cosmetics"] = new JsonObject { ["owned"] = 5, ["total"] = 900 }, ["granted"] = 0 },
            };
        }
    }
}
