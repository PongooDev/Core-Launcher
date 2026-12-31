using System.Globalization;
using System.IO.Compression;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Native;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>What counts as a crash, what the engine's log says of it, and that its log is kept and cleaned.</summary>
public sealed class CrashTests
{
    private const string Violation = """
        [2026.12.30-12.37.13:434][306]LogWindows: Error: === Critical error: ===
        [2026.12.30-12.37.13:434][306]LogWindows: Error: Fatal error!
        [2026.12.30-12.37.13:434][306]LogWindows: Error: Unhandled Exception: EXCEPTION_ACCESS_VIOLATION reading address 0x0000000000000010
        [2026.12.30-12.37.13:434][306]LogWindows: Error: [Callstack] 0x00007ff6a1b2c3d4 FortniteClient-Win64-Shipping.exe!UnknownFunction []
        [2026.12.30-12.37.13:440][306]LogExit: Executing StaticShutdownAfterError
        """;

    [Theory]
    [InlineData(0u, false)] // closed by the player, or its match is over
    [InlineData(1u, false)] // stopped by the launcher or in Task Manager
    [InlineData(0xC000013Au, false)] // the server's console window was closed
    [InlineData(0xC000026Bu, false)] // the user logged off
    [InlineData(0x40010004u, false)]
    [InlineData(3u, true)] // the engine's fatal error
    [InlineData(0xC0000005u, true)]
    [InlineData(0xC0000409u, true)]
    [InlineData(0xCFFFFFFFu, true)] // Windows ended a hung game
    public void OnlyAGameThatWentDownByItselfCrashed(uint code, bool crashed) => Assert.Equal(crashed, GameCrash.IsCrash(code));

    [Theory]
    [InlineData("LogWindows: Error: === Critical error: ===\nRan out of memory allocating 67108864 bytes", CrashCause.Memory)]
    [InlineData("Fatal error!\nOut of video memory trying to allocate a rendering resource", CrashCause.VideoMemory)]
    [InlineData("Fatal error!\nUnreal Engine is exiting due to D3D device being lost. (Error: 0x887A0006 - 'HUNG')", CrashCause.Graphics)]
    [InlineData("Fatal error!\nCorrupt data found, please verify your installation.", CrashCause.Files)]
    [InlineData("Fatal error!\nAssertion failed: Index >= 0", CrashCause.Unknown)]
    public void TheEndOfTheLogNamesWhatThePlayerCanDoSomethingAbout(string end, CrashCause cause) => Assert.Equal(new EngineLogEnd(true, false, cause), EngineLog.Judge(end));

    [Fact]
    public void AHangIsToldFromAGameThatWasClosed()
    {
        Assert.True(EngineLog.Judge("LogCore: Error: Hang detected on GameThread (thread hasn't sent a heartbeat for 60.00 seconds):").Hang);
        Assert.Equal(new EngineLogEnd(false, false, CrashCause.Unknown), EngineLog.Judge("LogD3D11RHI: Out of video memory once\nLogExit: Exiting."));
    }

    private static void Write(string path, DateTime opened, DateTime written, string text = Violation)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"\uFEFFLog file open, {opened.ToString("MM/dd/yy HH:mm:ss", CultureInfo.InvariantCulture)}\n{text}");
        File.SetLastWriteTime(path, written);
    }

    [Fact]
    public void TheLogOfTheServerThatCrashedIsFoundAmongTheOthers()
    {
        using var folder = new TempFolder();
        var start = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Local);
        var exit = start.AddMinutes(30);
        Write(folder.Combine("FortniteGame-backup-2026.12.30-11.00.00.log"), start.AddSeconds(3), exit);
        Write(folder.Combine("FortniteGame.log"), start.AddHours(-1), exit); // an older server, closed at the same moment
        Write(folder.Combine("FortniteGame_2.log"), start.AddSeconds(20), exit.AddMinutes(-12)); // another one's, which ended before
        Write(folder.Combine("FortniteGame_3.log"), start.AddSeconds(3), exit.AddSeconds(-1));
        Write(folder.Combine("FortniteGame_4.log"), start.AddSeconds(2), exit);

        // Still written: it belongs to a server that runs.
        using (new FileStream(folder.Combine("FortniteGame_4.log"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.Equal(folder.Combine("FortniteGame_3.log"), EngineLog.Find(folder.Path, start.ToUniversalTime(), exit.ToUniversalTime()));
        }

        Assert.Null(EngineLog.Find(folder.Path, exit.ToUniversalTime(), exit.AddMinutes(1).ToUniversalTime()));
        Assert.Null(EngineLog.Find(folder.Combine("Gone"), start, exit));
    }

    [Fact]
    public void OnlyTheLastFewCrashesAreKept()
    {
        using var folder = new TempFolder();
        Write(folder.Combine("FortniteGame.log"), DateTime.Now, DateTime.Now);
        for (var process = 1; process <= EngineLog.Kept + 3; ++process)
        {
            var kept = EngineLog.Keep(folder.Combine("FortniteGame.log"), folder.Combine("Core"), process)!;
            File.SetLastWriteTimeUtc(kept, new DateTime(2026, 12, 30, 0, process, 0, DateTimeKind.Utc));
        }

        // The newest by its own time is the one just written.
        Assert.Equal(EngineLog.Kept, Directory.GetFiles(folder.Combine("Core")).Length);
        Assert.False(File.Exists(folder.Combine("Core", "Game_log_1.txt")));
        Assert.True(File.Exists(folder.Combine("Core", $"Game_log_{EngineLog.Kept + 3}.txt")));
    }

    [Fact]
    public void TheEnginesLogIsPackedWithoutTokensNamesAndAddresses()
    {
        using var folder = new TempFolder();
        var core = folder.Combine("Core");
        Directory.CreateDirectory(core);
        File.WriteAllText(Path.Combine(core, "Server_log_77.txt"), "Core Server\n");
        File.WriteAllText(Path.Combine(core, "Game_log_77.txt"), $"""
            Log file open, 12/30/26 12:00:01
            LogInit: Build: ++Fortnite+Release-15.50-CL-15526472
            LogInit: OS: Windows 10, CPU: Some CPU, GPU: Some GPU
            LogInit: Computer: SECRETPC
            LogInit: User: SecretUser
            LogInit: Command Line: -AUTH_LOGIN=SecretUser -AUTH_PASSWORD=secretpassword -AUTH_TYPE=epic
            LogInit: Login ID: 0123456789abcdef0123456789abcdef
            [2026.12.30-12.01.00:000][  1]LogPakFile: Display: Mounted C:\Users\SecretUser\Fortnite\pakchunk0-WindowsClient.pak
            [2026.12.30-12.01.01:000][  2]LogLoad: LoadMap: 203.0.113.9/Game/Maps/Frontend?Name=SecretUser?EncryptionToken=abcdefsecret
            [2026.12.30-12.01.01:000][  2]LogOnlineAccount: Display: [MCP] secrettoken eg1~secret
            [2026.12.30-12.01.01:000][  2]LogHttp: Verbose: GET http://203.0.113.9:5595/account/api/public/account/secretid
            [2026.12.30-12.01.01:000][  2]LogParty: SecretUser joined
            a line that belongs to LogParty, secretline
            [2026.12.30-12.01.02:000][  3]LogStreaming: Error: Couldn't find file for package /Game/Thing
            [2026.12.30-12.01.03:000][  4]LogOnline: Fatal: something broke
            and this is why
            {Violation}
            """);
        var picked = LogBundle.Pick(folder.Path, core, []);
        Assert.Equal(["Game_log_77.txt", "Server_log_77.txt"], picked.Select(log => log.Name).Order());
        Assert.Equal("Game_log_77.txt", LogBundle.Pick(folder.Path, core, [], crash: [Path.Combine(core, "Game_log_77.txt")])[0].Name);

        var zip = LogBundle.Write(picked, new LogRedactor([("SecretUser", "[user]")], []), "", folder.Path, DateTime.Now, TestContext.Current.CancellationToken);
        using var archive = ZipFile.OpenRead(zip.Path);
        using var reader = new StreamReader(archive.GetEntry("Game_log_77.txt")!.Open());
        var text = reader.ReadToEnd();
        Assert.DoesNotContain("secret", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("203.0.113.9", text);
        Assert.DoesNotContain("0123456789abcdef", text);
        foreach (var kept in new[] { "Log file open", "15.50-CL-15526472", "GPU: Some GPU", "pakchunk0-WindowsClient.pak", "Game/Maps/Frontend", "LogStreaming", "something broke", "and this is why",
            "EXCEPTION_ACCESS_VIOLATION", "FortniteClient-Win64-Shipping.exe!UnknownFunction", "StaticShutdownAfterError", "lines of other kinds were left out" })
        {
            Assert.Contains(kept, text);
        }
    }

    /// <summary>A real process that ends like the engine: wscript has no window, and the script's exit code is its own.</summary>
    [Fact]
    public async Task ACrashedServersOwnLogIsKeptAndAStoppedOneHasNone()
    {
        using var folder = new TempFolder();
        using var job = new JobObject();
        var dll = Path.Combine(Environment.SystemDirectory, "msftedit.dll");
        var build = new BuildSettings { Path = folder.Path, Executable = "Game.exe" };
        Directory.CreateDirectory(Path.GetDirectoryName(build.ExecutablePath)!);
        var paths = new LauncherPaths(folder.Combine("Data")) { GameUserDir = folder.Combine("User") };
        var logs = Path.Combine(paths.ServerSaved, "Logs");
        Directory.CreateDirectory(logs);

        RunningGame Run(string script)
        {
            var file = folder.Combine($"{Guid.NewGuid():N}.js");
            File.WriteAllText(file, script);
            var process = GameProcess.Start(new GameLaunch(Path.Combine(Environment.SystemDirectory, "wscript.exe"), $"//B //Nologo \"{file}\"", [], true), job);
            return new RunningGame(new GameStart("Server 1", build, [DllRole.Server], "", true, new LogChannel("Server 1")), process, [(DllRole.Server, dll)],
                paths, new LogChannel("Launcher"), fallbackLogs: folder.Combine("Fallback"));
        }

        using (var crashing = Run("WScript.Sleep(2500); WScript.Quit(3);"))
        {
            Write(Path.Combine(logs, "FortniteGame.log"), DateTime.Now, DateTime.Now);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(build.ExecutablePath)!, CoreDlls.LogFileName(DllRole.Server, crashing.Id)), "Core\n");
            await crashing.Finished.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
            Assert.NotNull(crashing.Crash);
            Assert.Equal(3u, crashing.Crash.Code);
            Assert.Equal([$"Game_log_{crashing.Id}.txt", $"Server_log_{crashing.Id}.txt"], crashing.Crash.Logs.Select(Path.GetFileName).Order());
            Assert.All(crashing.Crash.Logs, log => Assert.Equal(paths.CoreLogs, Path.GetDirectoryName(log)));
        }

        using (var closed = Run("WScript.Quit(0);"))
        {
            Write(Path.Combine(logs, "FortniteGame.log"), DateTime.Now, DateTime.Now, "LogExit: Exiting.");
            await closed.Finished.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
            Assert.Null(closed.Crash);
        }

        using var stopped = Run("WScript.Sleep(60000);");
        stopped.Terminate();
        await stopped.Finished.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        Assert.Null(stopped.Crash);
    }

    [Fact]
    public void HomeSaysWhatCrashedAndWhatToTry()
    {
        var build = new BuildSettings { Name = "Fortnite 15.50", Path = @"C:\Gone" };
        GameCrash Crash(CrashCause cause, bool hang = false, uint code = 0xC0000005) => new(DateTimeOffset.Now, code, TimeSpan.FromMinutes(75), hang, cause, []);
        Assert.Equal("Fortnite 15.50 crashed after 1 h 15 min (0xC0000005). The graphics card ran out of memory. Turn Fortnite's graphics down.", LauncherHost.CrashMessage(build, Crash(CrashCause.VideoMemory)));
        Assert.StartsWith("Fortnite 15.50 stood still and closed after 1 h 15 min.", LauncherHost.CrashMessage(build, Crash(CrashCause.Unknown, hang: true, code: 0)));
        Assert.Contains("closed by itself 5 s after it started", LauncherHost.CrashMessage(build, Crash(CrashCause.Unknown) with { Ran = TimeSpan.FromSeconds(5) }));
    }
}
