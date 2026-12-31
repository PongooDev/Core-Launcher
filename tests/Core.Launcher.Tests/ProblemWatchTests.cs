using System.Web;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Which problems Corey tells, what he says to try, and that a report is offered only when the player can't put it right.</summary>
public sealed class ProblemWatchTests : IDisposable
{
    private static readonly ProblemAround Fine = new("14.60", BuildSupport.Full);
    private readonly string _folder = Directory.CreateTempSubdirectory("problems").FullName;
    private DateOnly _today = new(2026, 12, 31);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private LookStore Look() => new(Path.Combine(_folder, "look.json"));

    private static ServerSlotView Slot(int failed, string? hint = null, bool timedOut = false, GameCrash? crash = null, bool held = false) =>
        new(1, ServerState.Waiting, null, null, failed, [], "", held, true, LastCrash: crash, FailedStarts: failed, TimedOut: timedOut, Hint: hint);

    private static GameCrash Crash(uint code = 0xC0000005, CrashCause cause = CrashCause.Unknown) => new(DateTimeOffset.UnixEpoch, code, TimeSpan.FromMinutes(5), false, cause, ["Server_log_1.txt"]);

    private static SeenProblem? Starts(ServerSlotView slot, ProblemAround? around = null, params string[] log) => Problems.Starts(slot, "Server 1", around ?? Fine, log);

    [Fact]
    public void AServerThatKeepsFailingIsReported()
    {
        Assert.Null(Starts(Slot(2)));
        Assert.Null(Starts(Slot(5, held: true)));
        var problem = Starts(Slot(3, crash: Crash(0xC0000409)), null, "[Error] Finder: AFortQuickBars not found", "[Fatal] Startup aborted: required addresses are missing", "bye")!;
        Assert.Equal((ProblemStep.Report, ReportAbout.Game, "Report it"), (problem.Step, problem.About, problem.Button));
        Assert.Contains("3 times in a row", problem.Say);
        Assert.Contains("Unpack the build again", problem.Say);
        Assert.Equal("A server stopped before it was ready, 3 times in a row (0xC0000409). Its log says: Startup aborted: required addresses are missing", problem.Words);
        Assert.Contains("wasn't ready in time", Starts(Slot(3, timedOut: true))!.Words);
    }

    /// <summary>Servers that run fine log these too.</summary>
    [Fact]
    public void HarmlessLinesAreNotBlamed()
    {
        var problem = Starts(Slot(3), null, "[Error] Finder: AFortQuickBars not found", "[Info] Finder: server sites resolved, 11 missing")!;
        Assert.DoesNotContain("Finder", problem.Words + problem.Say);
    }

    [Fact]
    public void WhatThePlayerCanPutRightComesFirst()
    {
        var hint = Starts(Slot(3, "Only 0.5 GB of memory is free"))!;
        Assert.Equal((ProblemStep.Servers, "Show me"), (hint.Step, hint.Button));
        Assert.EndsWith("Only 0.5 GB of memory is free.", hint.Say);
        Assert.Contains("Its card on Servers", Starts(Slot(3, new string('x', 300)))!.Say);
        Assert.Equal(ProblemStep.Builds, Starts(Slot(3), null, "[Error] Finder: runtime resolution stopped at GUObjectArray; the exe's code isn't one Core can read")!.Step);
        Assert.Equal(ProblemStep.Builds, Starts(Slot(3), new ProblemAround("12.20", BuildSupport.Unsupported))!.Step);
        Assert.Equal(ProblemStep.Update, Starts(Slot(3), Fine with { Update = true })!.Step);
        Assert.Equal(ProblemStep.Dlls, Problems.Game(Crash(), Fine with { OwnDlls = true }).Step);
        Assert.Equal(ProblemStep.Servers, Problems.Crash("Server 1", Crash(cause: CrashCause.Memory), Fine).Step);
        Assert.Equal(ProblemStep.Builds, Problems.Game(Crash(cause: CrashCause.Files), Fine).Step);
    }

    [Fact]
    public void ACrashIsReportedWithItsLogs()
    {
        var game = Problems.Game(Crash(), Fine);
        Assert.Equal((ProblemStep.Report, "Fortnite crashed after 5 minutes (0xC0000005)."), (game.Step, game.Words));
        Assert.Equal(["Server_log_1.txt"], game.Logs);
        Assert.Contains("still in development", Problems.Crash("Server 1", Crash(), new ProblemAround("16.00", BuildSupport.InProgress)).Say);
        Assert.Equal((ProblemStep.Report, ReportAbout.Backend, "Core-Backend stopped while starting: TypeError: x."),
            Problems.Backend("Core-Backend stopped while starting: TypeError: x. Logs → Backend has the rest.", Fine) is var backend ? (backend.Step, backend.About, backend.Words) : default);
    }

    [Theory]
    [InlineData(true, "TypeError: x is not a function")]
    [InlineData(false, "Error: listen EADDRINUSE: address already in use")]
    [InlineData(false, "Error: listen EACCES: permission denied")]
    [InlineData(false, "Error: EPERM: operation not permitted, open 'x'")]
    [InlineData(false, "Error: ENOSPC: no space left on device")]
    public void OnlyTheBackendsOwnErrorsAreItsFault(bool own, string line) => Assert.Equal(own, BackendHost.IsOwnFault([line]));

    [Fact]
    public void EachProblemIsToldOnceADayAlsoAfterARestart()
    {
        var watch = new ProblemWatch(Look(), () => _today);
        var crash = Problems.Game(Crash(), Fine);
        Assert.False(watch.See(null));
        Assert.True(watch.See(crash));
        Assert.Same(crash, watch.Take());
        Assert.Null(watch.Take());
        Assert.False(watch.See(Problems.Game(Crash(), Fine)));

        // Another one is another one.
        Assert.True(watch.See(Problems.Game(Crash(0xC0000409), Fine)));

        watch = new ProblemWatch(Look(), () => _today);
        Assert.False(watch.See(crash));
        _today = _today.AddDays(1);
        Assert.True(watch.See(crash));
        watch.Take();
        Assert.Equal([crash.Key], Look().Current.ProblemsTold.Keys);
    }

    [Fact]
    public void AProblemNobodyHeardOfIsNotUsedUpAndOneThatIsOverIsNotTold()
    {
        var watch = new ProblemWatch(Look(), () => _today);
        watch.See(Starts(Slot(3)));
        watch.Over(2);
        Assert.NotNull(watch.Pending);
        watch.Over(1);
        Assert.Null(watch.Take());
        Assert.True(watch.See(Starts(Slot(3))));
    }

    [Fact]
    public void WhoeverSwitchedCoreyOffHearsNothing()
    {
        var look = Look();
        look.Change(settings => settings.Corey = false);
        var watch = new ProblemWatch(look, () => _today);
        Assert.False(watch.See(Starts(Slot(3))));
        Assert.Null(watch.Pending);
    }

    /// <summary>What a log line or an error may bring along doesn't get into the address.</summary>
    [Fact]
    public void NothingPrivateGetsIntoTheAddress()
    {
        const string Secret = @"JaneGamer on DESKTOP-J4N3 at 203.0.113.7:7777, token 0123456789abcdef0123456789abcdef, C:\Users\Jane Doe\Builds\14.60\x.dll";
        var redactor = SupportLogs.Redactor(new LauncherSettings { PlayerName = "JaneGamer", Password = "Hunter2Hunter2", Servers = { RemoteName = "DESKTOP-J4N3" } }, []);
        SeenProblem[] seen = [Starts(Slot(3), null, $"[Fatal] {Secret}")!, Starts(Slot(3), null, $"[Fatal] Can't open C:\\Users\\Jane Doe\\Builds\\{new string('x', 200)}.dll")!, Problems.Backend(Secret, Fine), Problems.Game(Crash(), Fine)];
        foreach (var problem in seen)
        {
            Assert.Equal(ProblemStep.Report, problem.Step);
            var url = BugReport.Link(problem.About, problem.Words, new ReportFacts("v2.0.17", "14.60", 14786821, "build-1234", "1.2.3"), redactor).Url;
            Assert.StartsWith($"https://github.com/PongooDev/{(problem.About == ReportAbout.Backend ? "Core-Backend" : "CoreV2")}/issues/new?template=bug_report.yml", url);
            var text = HttpUtility.UrlDecode(url);
            Assert.All(["Jane", "Doe", "J4N3", "203.0.113", "0123456789abcdef", "Users"], secret => Assert.DoesNotContain(secret, text));
            Assert.All(["14.60", "v2.0.17", "build-1234", "1.2.3"], fact => Assert.Contains(fact, text));
        }
    }
}
