using System.Text.RegularExpressions;
using Core.Launcher.Hosting;

namespace Core.Launcher.Tests;

/// <summary>What Corey answers to typed questions, against a made-up launcher state.</summary>
public sealed class CoreyHelpTests
{
    [Theory]
    [InlineData("how do i turn on bots", "Epic's own bots")]
    [InlineData("hwo do i enabel bots??", "Epic's own bots")]
    [InlineData("bots pls", "Epic's own bots")]
    [InlineData("can i have ai players in my lobby", "Force player AIs")]
    [InlineData("how to get bots in chapter 1", "Bot count (100 is the most)")]
    [InlineData("ch1 bots", "Bot count (100 is the most)")]
    [InlineData("make the bots harder", "Bot skill")]
    [InlineData("bots r way too eazy", "Bot skill")]
    [InlineData("the play button doesnt work", "Ready to play")]
    [InlineData("why cant i play", "Ready to play")]
    [InlineData("game wont start bro", "Ready to play")]
    [InlineData("my game keeps crashing", "antivirus")]
    [InlineData("fortnite crashs", "antivirus")]
    [InlineData("stuck on loading screen", "one of them Ready")]
    [InlineData("infinite loding screen", "one of them Ready")]
    [InlineData("how do i play with my homies", "One of you hosts")]
    [InlineData("can my freind join me", "One of you hosts")]
    [InlineData("what ports do i need to forward", "TCP 5595")]
    [InlineData("port forwarding", "TCP 5595")]
    [InlineData("free vbucks pls", "you're the bank")]
    [InlineData("how do i get v-bucks", "you're the bank")]
    [InlineData("gimme all the skins", "Grant full locker")]
    [InlineData("unlock full lokcer", "Grant full locker")]
    [InlineData("where do i turn off the musik", "note at the top right")]
    [InlineData("matchmaking takes forever", "server of its own")]
    [InlineData("i'm stuck in queue", "server of its own")]
    [InlineData("how to turn on ltms", "All game modes on")]
    [InlineData("enable limited time modes", "All game modes on")]
    [InlineData("change warmup time", "Warmup Island Duration")]
    [InlineData("the warmup is too long", "Warmup Island Duration")]
    [InlineData("late joining", "Late Joining During Warmup")]
    [InlineData("how do i ban someone", "Kick only throws them out")]
    [InlineData("where are my logs", "one tab each")]
    [InlineData("how do i change my username", "top right")]
    [InlineData("item shop", "Historical Shop")]
    [InlineData("how do i put a video on the creative tv", "Custom Video ID")]
    [InlineData("custom video id", "16 characters")]
    [InlineData("discord link", "Right here")]
    [InlineData("will epic ban me", "never logs in to Epic")]
    [InlineData("cheat commands", "corecheats")]
    [InlineData("server crashed", "starts again by itself")]
    [InlineData("set the warmup to 45 seconds", "Warmup Island Duration")]
    [InlineData("my bots are stuck", "Epic's own bots")]
    [InlineData("why cant i play??", "Ready to play")]
    [InlineData("how many wins do i have", "3 wins, 40 eliminations")]
    public async Task UnderstandsTyposAndSlang(string question, string part)
    {
        var answer = await Corey(new State { Hosting = true }).AskAsync(question, CancellationToken.None);
        Assert.True(answer.Known);
        Assert.Contains(part, answer.Text);
    }

    [Theory]
    [InlineData("what is the capital of france")]
    [InlineData("qwertzuiop")]
    [InlineData("can you do my homework")]
    [InlineData("recipe for pancakes")]
    public async Task SaysWhatHeCanDoWhenHeDoesNotKnow(string question)
    {
        var answer = await Corey(new State()).AskAsync(question, CancellationToken.None);
        Assert.False(answer.Known);
        Assert.DoesNotContain(answer.Actions, action => action.Label == "Open the Discord");
        Assert.Contains((await answer.Actions.Single(action => action.Label == "What can you help me with?").Reply!()).Actions, action => action.Label == "Play with a friend");
    }

    [Theory]
    [InlineData("hi")]
    [InlineData("hey corey")]
    [InlineData("how are you?")]
    [InlineData("tell me a joke")]
    [InlineData("who made you")]
    [InlineData("thx")]
    [InlineData("dance")]
    [InlineData("where we dropping")]
    [InlineData("bye")]
    public async Task SmallTalkIsKnownAndAsksNothingBack(string question)
    {
        var answer = await Corey(new State()).AskAsync(question, CancellationToken.None);
        Assert.True(answer.Known);
        Assert.False(answer.Check);
        Assert.NotEmpty(answer.Text);
    }

    [Fact]
    public async Task DoesNotTellTheSameJokeTwiceInARow()
    {
        var corey = Corey(new State());
        var last = "";
        for (var time = 0; time < 20; ++time)
        {
            var joke = (await corey.AskAsync("tell me a joke", CancellationToken.None)).Text;
            Assert.NotEqual(last, joke);
            last = joke;
        }
    }

    [Fact]
    public async Task LooksAtTheRealStateFirst()
    {
        var state = new State { NeedsFix = true, Status = "Fortnite.exe can't be found", FixLabel = "Choose build folder" };
        var answer = await Corey(state).AskAsync("Why can't I press Play?", CancellationToken.None);
        Assert.Contains("Fortnite.exe can't be found", answer.Text);
        await answer.Actions.Single(action => action.Label == "Choose build folder").Run();
        Assert.Equal(1, state.Fixed);

        Assert.Contains("hosting is off", (await Corey(new State()).AskAsync("why is my server not ready", CancellationToken.None)).Text);
        Assert.Contains("friend's backend", (await Corey(new State { OwnBackend = false }).AskAsync("why is my server not ready", CancellationToken.None)).Text);
    }

    [Fact]
    public async Task FollowsUpWhenTheFirstAnswerDidNotHelp()
    {
        var corey = Corey(new State());
        var first = await corey.AskAsync("game crashes", CancellationToken.None);
        Assert.True(first.Check);
        var second = await corey.AskAsync("no", CancellationToken.None);
        Assert.NotEqual(first.Text, second.Text);
        Assert.Contains("Restart the launcher", second.Text);
        Assert.Contains("we need to see the logs", (await corey.AskAsync("still crashes", CancellationToken.None)).Text);
        var third = await corey.AskAsync("nope", CancellationToken.None);
        Assert.Contains("Report a bug", third.Text);
    }

    [Fact]
    public async Task OnAFriendsBackendThePanelIsTheHosts()
    {
        var answer = await Corey(new State { OwnBackend = false }).AskAsync("turn on bots", CancellationToken.None);
        Assert.StartsWith("You're on a friend's backend right now, so ask the host.", answer.Text);
        Assert.DoesNotContain(answer.Actions, action => action.Label.Contains("panel", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task OpensThePanelOnTheRightPage()
    {
        var doors = new Doors();
        var answer = await Corey(new State(), doors).AskAsync("give me vbucks", CancellationToken.None);
        await answer.Actions.Single(action => action.Label == "Admin panel: Players").Run();
        Assert.Equal("#/players", doors.Last);
    }

    [Theory]
    [InlineData("14.60", "how do i start the live event", "Devourer of Worlds (live event)")]
    [InlineData("12.41", "start event", "Astronomical")]
    [InlineData("12.41", "how do i start the travis scott event", "north of Sweaty Sands")]
    [InlineData("10.40", "how to do the black hole", "The End (live event)")]
    [InlineData("7.20", "start ice king event", "Start in 5 minutes")]
    [InlineData("14.60", "travis scot concert", "is on 12.41, and you've picked 14.60")]
    [InlineData("13.40", "start the event", "no big live event in 13.40")]
    public async Task KnowsTheLiveEventOfTheBuild(string version, string question, string part)
    {
        var state = new State { BuildVersion = Version.Parse(version), Build = "Fortnite " + version };
        Assert.Contains(part, (await Corey(state).AskAsync(question, CancellationToken.None)).Text);
    }

    [Fact]
    public async Task SaysWhenTheBuildDoesNotHaveIt()
    {
        var state = new State { BuildVersion = new Version(7, 40), Build = "Fortnite 7.40" };
        Assert.Contains("not in 7.40", (await Corey(state).AskAsync("custom video id", CancellationToken.None)).Text);
        Assert.Contains("Core's own bots", (await Corey(state).AskAsync("how do i turn on bots", CancellationToken.None)).Text);
    }

    [Fact]
    public async Task KnownFailuresInTheLogsGetAnAnswerWithoutTheLine()
    {
        var state = new State { LauncherLog = ["[20:01:02.003] Server 1: started (pid 4)", "[20:01:09.120] Server 1: exited with 0xC0000005; next start in 5 s, player Bob at 203.0.113.9"] };
        var answer = await Corey(state).AskAsync("whats wrong", CancellationToken.None);
        Assert.Contains("A server crashed", answer.Text);
        Assert.DoesNotContain("Bob", answer.Text);
        Assert.DoesNotContain("203.0", answer.Text);
        Assert.Contains(answer.Actions, action => action.Label == "Report a bug");
    }

    [Fact]
    public async Task AddressesAndFoldersInAStatusAreNotRepeated()
    {
        var state = new State { NeedsFix = true, Status = @"Can't reach 203.0.113.9:5595, see C:\Users\Bob\AppData\x.log", FixLabel = "Try again" };
        var text = (await Corey(state).AskAsync("is something broken", CancellationToken.None)).Text;
        Assert.DoesNotContain("203.0", text);
        Assert.DoesNotContain("Bob", text);
        Assert.Contains("that address", text);
    }

    [Fact]
    public void SuggestsWhatFitsNow()
    {
        Assert.Equal(4, Corey(new State()).Suggestions.Count);
        Assert.Equal("Why can't I press Play?", Corey(new State { NeedsFix = true, Status = "No build", FixLabel = "Choose" }).Suggestions[0]);
        Assert.DoesNotContain("Why can't I press Play?", Corey(new State()).Suggestions);
    }

    [Theory]
    [InlineData("my server exited with 0xC0000409, next start in 5 s", "[Fatal]")]
    [InlineData("0xC0000005 at FortniteClient-Win64-Shipping.exe+0x14FA3", "A real crash")]
    [InlineData("exited with 0x1", "no crash")]
    [InlineData("exit code 3 on my sever", "end of its log")]
    [InlineData("what does 0xC0000374 mean", "Others I'd have to guess")]
    [InlineData("the log says Finder: AFortQuickBars not found", "Mostly harmless")]
    [InlineData("can i play 16.40", "in development")]
    public async Task KnowsWhatServersSay(string question, string part)
    {
        var answer = await Corey(new State { Hosting = true }).AskAsync(question, CancellationToken.None);
        Assert.True(answer.Known, answer.Text);
        Assert.Contains(part, answer.Text);
    }

    [Theory]
    [InlineData("how do i play the Zero Crisis event")]
    [InlineData("start the zero crisis finale")]
    [InlineData("zero crises event doesnt start")]
    [InlineData("can i play the season 16 event")]
    public async Task KnowsHowToPlayTheZeroCrisis(string question)
    {
        var on = await Corey(new State { Build = "Fortnite 16.00", BuildVersion = new(16, 0), Hosting = true }).AskAsync(question, CancellationToken.None);
        Assert.Contains("Wait until that server says Ready, and only then start Fortnite", on.Text);
        Assert.Contains("It's for 16.00", (await Corey(new State { Hosting = true }).AskAsync("how do i play the zero crisis event", CancellationToken.None)).Text);
    }

    [Theory]
    [InlineData("the pump shotgun doesnt reload after i swim", "Game")]
    [InlineData("when i build a ramp it's invisible, the wall too", null)]
    [InlineData("my ramps are invisible", "Game")]
    [InlineData("the zipline never lets go of me", "Game")]
    [InlineData("quests vanished after the match with my friend", "Backend")]
    [InlineData("launcher stuck in the tray", "Launcher")]
    [InlineData("how do i reload the shotgun", null)]
    [InlineData("my bike is broken", null)]
    [InlineData("my homework never ends", null)]
    public void KnowsABugWhenHeHearsOne(string said, string? about) => Assert.Equal(about, new BugTalk(HelpData.Load().Bug).About(said)?.ToString());

    [Fact]
    public async Task ABugIsReportedInThePlayersWordsAndOnlyAfterAYes()
    {
        var doors = new Doors();
        var corey = Corey(new State { Hosting = true }, doors);
        var answer = await corey.AskAsync("the zipline never lets go of me", CancellationToken.None);
        Assert.Contains("Restart the launcher first", answer.Text);
        Assert.Equal(["Report a bug"], answer.Actions.Select(action => action.Label));
        Assert.Empty(doors.Last);
        await corey.AskAsync("yes", CancellationToken.None);
        Assert.Equal("Game: the zipline never lets go of me", doors.Last);

        // Another thing said, and the button is about nothing in particular again.
        var other = await corey.AskAsync("how do i report a bug", CancellationToken.None);
        await other.Actions.First(action => action.Label == "Report a bug").Run();
        Assert.Equal("report", doors.Last);
    }

    [Fact]
    public async Task ABugThatMayBeFixedAlreadyIsNotReported()
    {
        var old = await Corey(new State { UpdateAvailable = true }).AskAsync("the zipline never lets go of me", CancellationToken.None);
        Assert.Equal(["Update now"], old.Actions.Select(action => action.Label));
        var unknown = await Corey(new State { Build = "Fortnite 12.20", BuildVersion = new(12, 20) }).AskAsync("the zipline never lets go of me", CancellationToken.None);
        Assert.Contains("doesn't support 12.20 yet", unknown.Text);
        Assert.DoesNotContain(unknown.Actions, action => action.Label == "Report a bug");
    }

    [Fact]
    public async Task EveryQuestionOfTheFileFindsItsOwnAnswer()
    {
        var data = HelpData.Load();
        var corey = CoreyHelp.Matcher(data);
        var wrong = data.Answers.SelectMany(entry => (entry.Also ?? []).Prepend(entry.Ask).Select(phrase => (entry.Id, phrase, hits: corey.Whole(phrase) is { } whole ? [(whole, 1)] : corey.Find(phrase))))
            .Where(asked => asked.hits.Count == 0 || !asked.hits.TakeWhile(hit => hit.Score > 0.999).Any(hit => hit.Id == asked.Id)).Select(asked => $"{asked.Id}: {asked.phrase}").ToList();
        Assert.Empty(wrong);
        // Every button and condition of the file is one the code knows, in every state.
        foreach (var state in (State[])[new(), new() { OwnBackend = false }, new() { Hosting = true, BackendRunning = false, NeedsFix = true, FixLabel = "x" }, new() { Build = null, BuildVersion = null, UpdateAvailable = true, StreakDays = 3, GameRunning = true, ServerFailed = true, JustPlayed = true, JustUpdated = true }])
        {
            var asked = Corey(state);
            foreach (var entry in data.Answers)
            {
                var answer = await asked.AskAsync(entry.Ask, CancellationToken.None);
                Assert.True(answer.Known, entry.Ask);
                Assert.NotEmpty(answer.Text);
                Assert.DoesNotMatch(new Regex(@"\{\w+\}"), answer.Text);
            }
        }

        Assert.All(data.Answers.SelectMany(entry => (entry.Do ?? []).Concat(entry.When?.SelectMany(when => when.Do ?? []) ?? [])), name =>
            Assert.True(name.Contains(':') ? name.Split(':')[0] is not "ask" || data.Answers.Any(entry => entry.Id == name[4..].Split('=')[0]) || data.Events.Any(live => "event." + live.Id == name[4..]) : name == "fix" || data.Doing.ContainsKey(name), name));
    }

    internal static CoreyHelp Corey(State state, Doors? doors = null, IAdminActions? admin = null) => new(state, admin ?? new NoAdminActions(), doors ?? new Doors(), random: new Random(5));

    private sealed class NoAdminActions : IAdminActions
    {
        public Task<IReadOnlyList<AdminAction>> OffersAsync(IReadOnlyList<string> settings, string question, CancellationToken cancel) => Task.FromResult<IReadOnlyList<AdminAction>>([]);

        public Task<AdminResult> DoAsync(AdminAction action, CancellationToken cancel) => throw new InvalidOperationException("Nothing was offered");
    }

    internal sealed class Doors : IHelpDoors
    {
        public string Last { get; private set; } = "";

        public void Report(string words, ReportAbout about) => Last = $"{about}: {words}";

        public void Open(LauncherPage page) => Last = page.ToString();

        public void OpenSettings(int tab) => Last = $"settings {tab}";

        public void OpenPanel(string page) => Last = page;

        public Task<string> StatsAsync() => Task.FromResult("3 wins, 40 eliminations, 12 matches.");

        public bool Can(string what) => true;

        public Task DoAsync(string what)
        {
            Last = what;
            return Task.CompletedTask;
        }
    }

    /// <summary>A version as players type it means the build Core calls that: 4.5 is no 4.50, and 4.05 is none at all.</summary>
    [Theory]
    [InlineData("4.5", "Yes, 4.5 is supported.")]
    [InlineData("4.05", "There's no 4.05, so I take it you mean 4.5.")]
    [InlineData("4.4", "4.4.0, 4.4.1 and 4.4.2")]
    [InlineData("1.7", "Yes, 1.7.2")]
    [InlineData("7.4", "Yes, 7.40")]
    [InlineData("6.01", "Yes, 6.01")]
    [InlineData("4.3", "4.2 and 4.4.0")]
    [InlineData("season 4 work?", "4.0 to 4.5")]
    [InlineData("12", "12.00 to 12.61")]
    [InlineData("which season is 9.10", "9.10 is Chapter 1 Season 9.")]
    [InlineData("CL-4159770", "CL-4159770 is 4.5")]
    [InlineData("1111111", "I don't know CL-1111111")]
    public async Task KnowsEveryVersionAsItIsTyped(string question, string part) =>
        Assert.Contains(part, (await Corey(new State()).AskAsync(question, CancellationToken.None)).Text, StringComparison.Ordinal);

    internal sealed class State : ILauncherState
    {
        public string PlayerName { get; init; } = "Player";
        public string? Build { get; init; } = "Fortnite 14.60";
        public int Changelist => 0;
        public Version? BuildVersion { get; init; } = new(14, 60);
        public bool OwnBackend { get; init; } = true;
        public bool BackendRunning { get; init; } = true;
        public string BackendSummary => BackendRunning ? "Running" : "Starting";
        public bool CanOpenAdminPanel => BackendRunning;
        public bool Hosting { get; init; }
        public string ServersSummary => "1 of 2 ready";
        public bool GameLoading { get; init; }

        public bool GameRunning { get; init; }
        public string Status { get; init; } = "Ready to play";
        public bool NeedsFix { get; init; }
        public string FixLabel { get; init; } = "";
        public int Fixed { get; private set; }
        public string Error { get; init; } = "";
        public bool UpdateAvailable { get; init; }
        public bool ServerFailed { get; init; }
        public bool JustPlayed { get; init; }
        public bool JustUpdated { get; init; }
        public int StreakDays { get; init; }
        public string Support => "Fortnite 1.1 to 15.00";
        public string HostingRefusal { get; init; } = "";
        public string UpdateProblem { get; init; } = "";
        public IReadOnlyList<string> LauncherLog { get; init; } = [];

        public Task FixAsync()
        {
            ++Fixed;
            return Task.CompletedTask;
        }
    }
}
