using System.Text.RegularExpressions;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher.Tests;

/// <summary>Corey's trouble check: it names what is wrong now, and nothing else.</summary>
public sealed class CoreyTroubleTests
{
    // Whole logs of an evening without a problem, in the shapes the launcher, Core-Backend, Core and the game write.
    private const string LauncherEvening = """
        [19:58:44.956] Settings saved
        [19:58:45.238] Downloading Node.js v26.15.1 from https://nodejs.org/dist/v26.15.1/node-v26.15.1-win-x64.zip
        [19:58:45.355] Downloading Core.dll (14,409,728 bytes) from release build-2404
        [19:58:46.311] Release build-2404 ready
        [19:58:49.721] Node.js v26.15.1 installed
        [19:58:50.606] Installing Core-Backend main at e549bfc (no release yet) from https://github.com/PongooDev/Core-Backend/archive/e549bfc.zip
        [19:59:57.505] npm: added 96 packages in 7s
        [19:59:57.954] Core-Backend main-e549bfc installed
        [20:00:01.539] Core Launcher 2.0.0, data in D:\Core
        [20:00:01.549] Hosting on: keeping 3 server(s) running
        [20:00:01.720] Backend: starting D:\Core\Runtime\node.exe src\main.js --port 5595 --data D:\Core\Data in D:\Core\Backend
        [20:00:01.747] Backend: pid 20000
        [20:00:01.747] Backend: Windows refused the power throttling opt-out or the above normal priority; it may answer slower while the launcher is in the background
        [20:00:02.832] Discord Rich Presence: connected to Discord
        [20:00:03.239] Server assets: ServerAssets-15.20-CL-15070882.pak for CL 15070882
        [20:00:04.477] Backend: listening on port 5595
        [20:00:04.969] Server 1: starting D:\Builds\15.20\FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe -epicapp=Fortnite -epicenv=Prod -nullrhi -AUTH_PASSWORD=***
        [20:00:04.969] Server 1: loading D:\Core\Dlls\Release\build-2404\CoreRedirect.dll
        [20:00:04.981] Server 1: pid 12536, 2 DLL(s) queued, resumed
        [20:00:04.981] Server 1: Windows refused the power throttling opt-out; the server may slow down while its windows are minimized
        [20:00:05.024] Server 1: started (pid 12536)
        [20:00:05.062] Server 2: started (pid 14784)
        [20:00:08.269] Trusted the local backend's root certificate (0123456789ABCDEF) for the current user
        [20:00:27.290] Server 1: CoreRedirect.dll is loaded
        [20:00:27.294] Server 1: Core.dll is loaded
        [20:00:27.700] Server 1: QuickEdit is off in its console, so a click there can't pause the server
        [20:00:48.930] Server 1: "Server ready" after 44 s on UDP 7777; waiting for its matchmaking session
        [20:01:02.559] Server 1: ready after 58 s on UDP 7777 (matchmaking session registered 14 s after "Server ready")
        [20:01:02.559] Server 2: ready after 58 s on UDP 7778 (matchmaking session registered 14 s after "Server ready")
        [20:01:02.564] Firewall: adding inbound rules (private): TCP 5595; UDP 7777-7779
        [20:01:04.100] Firewall: rules added
        [20:02:10.000] Client Player: started (pid 777)
        [20:24:35.557] Server 1: pid 12536 exited with 0x00000000 after 00:24:31
        [20:24:35.557] Server 1: exited with 0x00000000; next start in 5 s
        [20:24:40.561] Server 1: started (pid 21424)
        [20:25:35.557] Server 1: ready after 55 s on UDP 7777 (matchmaking session registered 12 s after "Server ready")
        [20:40:12.000] Client Player: pid 777 exited with 0x00000000 after 00:38:02
        [20:41:47.663] Settings saved
        [20:41:47.700] Hosting off: stopping the servers
        [20:41:47.939] Server 1: pid 21424 exited with 0x00000001 after 00:17:07
        [20:41:47.946] Server 1: stopped
        [20:41:48.501] Server 2: Core.dll was not seen loaded before the process exited
        [20:41:48.501] Server 2: pid 14784 exited with 0x00000001 after 00:41:43
        [20:41:48.502] Server 2: stopped
        """;

    private const string BackendEvening = """
        [20:00:04.476] [Core] Listening on port 5595
        [20:00:04.502] [HTTP] 200 GET 192.0.2.1:5595/core/api/status
        [20:00:04.686] [Core] Local https on port 5595 too, for https://192.0.2.1:5595 (root 01234567..., made now): trust it in the launcher's Settings to buy V-Bucks on 7.00 and later
        [20:00:04.688] [Core] Answering the game's region pings on UDP port 22222 (admin panel: Matchmaking, Auto Region)
        [20:00:04.692] [Vivox] SIP server on UDP and TCP port 5060, RTP on UDP ports 5062-5199; issuer core, domain core.vivox.invalid
        [20:00:04.695] [Core] Remote access is off: only this PC can connect (turn it on in the admin panel to play with friends)
        [20:00:53.399] [HTTP] 204 DELETE 192.0.2.1:5595/account/api/oauth/sessions/kill?killType=OTHERS_ACCOUNT_CLIENT_SERVICE
        [20:00:54.018] [Creative] Suggested islands until 2027-01-01T00:00:00.000Z: none (nothing published)
        [20:00:54.091] [HTTP] 200 GET 192.0.2.1:5595/fortnite/api/cloudstorage/system/DefaultEngine.ini
        [20:00:55.000] [HTTP] 404 GET 192.0.2.1:5595/fortnite/api/unknown
        [20:00:55.100] [HTTP] 403 GET 192.0.2.1:5595/fortnite/api/game/v2/enabled_features
        [20:01:00.945] [Matchmaking] Session 0123456789abcdef created by CoreServer1 at 192.0.2.1:7777
        """;

    private const string ServerEvening = """
        [20:00:27.1] [Info] Server tick rate: 30 Hz (frame rate limit 30)
        [20:00:27.1] [Warning] Timer resolution: SetProcessInformation failed (1), frame waits may end on the system tick
        [20:00:27.2] [Error] Pak signing: FPakPlatformFile::Mount refused pakchunkcoreconfig-windowsclient_p.pak
        [20:00:27.3] [Info] Finder: UEngine::BroadcastNetworkFailure at +0x5238520 (NetworkFailureEvent +0xA00)
        [20:00:27.3] [Info] Finder: AFortInventory overflow checks found (overflow +0x28AEDA0, stack limit +0x28AF0C0, backpack limit +0x28AF5B0)
        [20:00:27.4] [Info] Finder: AFortGameSession::OnVerifyAuthComplete takes an FOnlineError and kicks only on a failed verify; it is left as it is
        [20:00:27.5] [Info] LogPlayspace: Finder: UPlayspaceComponent_PlayerSpawning::OnPlayspaceUserAdded is stripped, restored
        [20:00:27.6] [Info] Hook AFortGameModeZone::LandscapeFailsafeKillTick -> AFortPlayerPawn::LandscapeFailsafeKill: patched 0x5 bytes
        [20:00:48.9] [Info] Server ready
        LogMemory: Physical Memory: 9.12 GB used, 6.80 GB free, 15.92 GB total
        LogOnline: Warning: request rate limit reached, retrying
        LogNet: Port 7777 is already in use, trying 7778
        """;

    private static readonly HelpData Data = HelpData.Load();

    private static string[] Lines(string log) => log.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();

    private static async Task<string> Check(CoreyHelpTests.State state, string question = "whats wrong") =>
        (await CoreyHelpTests.Corey(state).AskAsync(question, CancellationToken.None)).Text;

    [Theory]
    [InlineData(LauncherEvening)]
    [InlineData(BackendEvening)]
    [InlineData(ServerEvening)]
    public void NoPatternMatchesAnyLineOfAHealthyEvening(string log)
    {
        foreach (var line in Lines(log).SelectMany(line => new[] { line, Regex.Replace(line, @"^\[[\d:.]+\] ", "") }))
        {
            foreach (var trouble in Data.Troubles)
            {
                Assert.False(trouble.Find is { } find && Regex.IsMatch(line, find, RegexOptions.IgnoreCase), $"{trouble.Find}: {line}");
                Assert.False(trouble.Shown is { } shown && Regex.IsMatch(line, shown, RegexOptions.IgnoreCase), $"{trouble.Shown}: {line}");
            }
        }
    }

    [Fact]
    public async Task AHealthyEveningIsFineAtEveryMoment()
    {
        var lines = Lines(LauncherEvening);
        for (var count = 0; count <= lines.Length; ++count)
        {
            var text = await Check(new CoreyHelpTests.State { Hosting = true, LauncherLog = lines[..count] });
            Assert.Matches("^(Nothing looks broken|I looked at your build)", text);
            Assert.DoesNotContain(Data.SmallTrouble, text);
        }
    }

    // The launcher's own sentences, made by the code that writes them where it can be asked.
    public static TheoryData<string, string> Said => new()
    {
        { "Server 2: " + BootRoom.LowMemory(new PcResources(1L << 30, 8, 0)), "too little free memory" },
        { "Server 2: couldn't start: " + Explain.StartFailure(8, @"D:\Builds\Game.exe"), "too little free memory" },
        { "Server 2: couldn't start: " + Explain.StartFailure(225, @"D:\Builds\Game.exe"), "antivirus took a file" },
        { "Couldn't install Core-Backend: There is not enough space on the disk. : 'D:\\Core\\x'", "drive on this PC is full" },
        { "Server 2: This copy of Fortnite 14.60 isn't complete: there are no game files (.pak) in D:\\Builds. Copy or unpack the whole build again.", "missing or broken files" },
        { "Server 2: This copy of Fortnite 14.60 is damaged: a.pak in D:\\Builds is cut short. Copy or download the build again.", "missing or broken files" },
        { "Backend: Port 5595 is already in use by node.exe. If Core-Backend is already running, choose \"Already running\" in Settings → Backend.", "another program is in its spot" },
        { "Backend: Windows won't let Core-Backend use port 5595: it is reserved for Hyper-V, WSL or Docker since Windows started. Choose another port in Settings → Backend.", "Windows took its spot" },
        { "Backend: Core-Backend's files are damaged (SyntaxError: Unexpected end of JSON input). Try again downloads them again; your accounts and progress stay.", "are broken" },
        { "Backend exited with code 134; restarting in 5 s", "crashed" },
        { "Server 2: stopped (ready timeout); next start in 5 s", "took too long" },
        { "Server 2: exited with 0xC0000005; next start in 5 s", "A server crashed. " },
    };

    [Theory]
    [MemberData(nameof(Said))]
    public async Task EachTroubleIsFoundUntilItIsOver(string line, string part)
    {
        string[] evening = [.. Lines(LauncherEvening), "[21:00:00.000] " + line, "[21:00:00.500] Server 1: ready after 58 s on UDP 7777 (x)"];
        Assert.Contains(part, await Check(new CoreyHelpTests.State { LauncherLog = evening }));

        string[] later = [.. evening, "[21:02:00.000] Server 2: ready after 58 s on UDP 7778 (x)", "[21:02:01.000] Backend: listening on port 5595", "[21:02:02.000] Core-Backend main-1234567 installed"];
        Assert.Matches("^(Nothing looks broken|I looked at your build)", await Check(new CoreyHelpTests.State { LauncherLog = later }));
    }

    [Fact]
    public async Task WhyDidMyServerStopAlsoKnowsWhatIsOver()
    {
        string[] log = ["[21:00:00.000] Server 2: exited with 0xC0000005; next start in 5 s", "[21:02:00.000] Server 2: ready after 58 s on UDP 7778 (x)"];
        Assert.Contains("crashed earlier", await Check(new CoreyHelpTests.State { LauncherLog = log }, "Why did my server stop?"));
        Assert.DoesNotContain("crashed earlier", await Check(new CoreyHelpTests.State { LauncherLog = log }));
    }

    [Fact]
    public async Task WhatKeepsNobodyFromPlayingComesLast()
    {
        var refused = Explain.Why(new System.Net.Http.HttpRequestException("rate limit exceeded", null, System.Net.HttpStatusCode.Forbidden));
        string[] firewall = ["[21:00:00.000] Firewall: rules not added (the Windows prompt was declined or the change failed)"];
        var text = await Check(new CoreyHelpTests.State { UpdateProblem = refused });
        Assert.Matches("^(Nothing looks broken|I looked at your build)", text);
        Assert.Contains("You can play as normal", text);
        Assert.Contains("friends in", await Check(new CoreyHelpTests.State { LauncherLog = firewall }));

        string[] both = ["[20:59:00.000] Server 1: exited with 0xC0000005; next start in 5 s", .. firewall];
        Assert.StartsWith("A server crashed", await Check(new CoreyHelpTests.State { UpdateProblem = refused, LauncherLog = both }));

        // The same refusal while a piece is missing does keep him from playing.
        var blocked = new CoreyHelpTests.State { NeedsFix = true, FixLabel = "Check again", UpdateProblem = refused, Status = $"The Core DLLs couldn't be downloaded: {refused}" };
        Assert.Contains("can't play yet", await Check(blocked));
    }

    [Fact]
    public void TheTextsNeedNoComputerKnowledge()
    {
        foreach (var text in Data.Troubles.SelectMany(trouble => new[] { trouble.Say, trouble.Was ?? "" }).Concat(Data.Fine).Append(Data.ServerDown))
        {
            Assert.DoesNotMatch(@"(?i)github|0x|\bdll|\bip\b|firewall|hyper-v|rate limit|exit code|log lines|https?:", text);
        }

        Assert.All(Data.Troubles, trouble => Assert.True(trouble.Find?.StartsWith('^') ?? trouble.Shown is not null));
    }
}
