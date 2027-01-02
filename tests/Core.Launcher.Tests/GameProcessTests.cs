using System.Collections;
using System.Runtime.InteropServices;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Native;
using Core.Launcher.Hosting.Processes;

namespace Core.Launcher.Tests;

public sealed class GameProcessTests
{
    private static readonly string System32 = Environment.SystemDirectory;
    private static readonly string Cmd = Path.Combine(System32, "cmd.exe");

    // A DLL cmd.exe never loads on its own.
    private static readonly string Probe = Path.Combine(System32, "msftedit.dll");

    private static GameLaunch Waiting(params string[] dlls) => new(Cmd, "/c ping -n 30 127.0.0.1 >nul", dlls, StartMinimized: true);

    /// <summary>
    /// Some PCs refuse every process the power throttling call, whatever it asks for, with ERROR_INVALID_FUNCTION (seen on
    /// Windows 11 with an i7-4790K). Any other refusal is the launcher's fault, so its test runs and fails.
    /// </summary>
    private static void SkipWithoutPowerThrottling()
    {
        const int InvalidFunction = 1;
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var state = new Kernel32.PROCESS_POWER_THROTTLING_STATE
        {
            Version = Kernel32.PROCESS_POWER_THROTTLING_CURRENT_VERSION,
            ControlMask = Kernel32.PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
        };
        var accepted = Kernel32.SetProcessInformation(self.SafeHandle, Kernel32.ProcessPowerThrottling, state, (uint)Marshal.SizeOf<Kernel32.PROCESS_POWER_THROTTLING_STATE>());
        Assert.SkipWhen(!accepted && Marshal.GetLastPInvokeError() == InvalidFunction,
            "Windows has no power throttling on this PC: SetProcessInformation(ProcessPowerThrottling) answers error 1 for every process");
    }

    [Fact]
    public async Task QueuedDllIsLoadedIntoTheNewProcess()
    {
        using var job = new JobObject();

        using (var control = GameProcess.Start(Waiting(), job))
        {
            Assert.Equal([Probe], await control.WaitForModulesAsync([Probe], TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken));
            control.Terminate();
        }

        using var injected = GameProcess.Start(Waiting(Probe), job);
        Assert.Empty(await injected.WaitForModulesAsync([Probe], TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        injected.Terminate();
        Assert.Equal(1u, await injected.Exited.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DllsThatLoadLateAreReportedLoadedAndNotMissing()
    {
        // A second server beside a running game: nothing is listed at first, then CoreRedirect, then Core (a 12.41 server's
        // log said NOT loaded after 15 s, and "Server ready" 27 s later).
        const string redirect = @"C:\Dlls\CoreRedirect.dll";
        const string core = @"C:\Dlls\Core.dll";
        var reads = 0;
        var seen = new List<string>();
        IReadOnlySet<string> Modules() => ++reads switch
        {
            < 5 => new HashSet<string>(),
            < 8 => new HashSet<string> { redirect },
            _ => new HashSet<string> { redirect, core },
        };

        var missing = await GameProcess.WaitForModulesAsync(Modules, [redirect, core], new TaskCompletionSource().Task,
            RunningGame.ModuleTimeout, TimeSpan.FromMilliseconds(1), seen.Add, TestContext.Current.CancellationToken);

        Assert.Empty(missing);
        Assert.Equal([redirect, core], seen);
        // 13.20's exe takes about 40 s of CPU before it runs the queued loads.
        Assert.True(RunningGame.ModuleTimeout >= TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task TheWaitForDllsEndsWithTheProcess()
    {
        var exited = new TaskCompletionSource();
        var waiting = GameProcess.WaitForModulesAsync(() => new HashSet<string>(), [Probe], exited.Task, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), null, TestContext.Current.CancellationToken);
        Assert.False(waiting.IsCompleted);

        exited.SetResult();

        Assert.Equal([Probe], await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AMissingDllSaysWhatTheHostCanDo()
    {
        const string core = @"C:\Dlls\Core.dll";
        Assert.Equal("Core.dll was not seen loaded before the process exited", RunningGame.MissingModule(core, exited: true, listWrong: false));
        var missing = RunningGame.MissingModule(core, exited: false, listWrong: false);
        Assert.Contains("Core.dll is NOT loaded after 180 s", missing);
        Assert.Contains(@"allow C:\Dlls,", missing);
        Assert.DoesNotContain("NOT loaded", RunningGame.MissingModule(core, exited: false, listWrong: true));
    }

    [Fact]
    public void AServerLaunchIsOptedOutOfPowerThrottling()
    {
        using var job = new JobObject();
        using var plain = GameProcess.Start(Waiting(), job);
        Assert.Null(plain.FullSpeedInBackground);
        plain.Terminate();

        SkipWithoutPowerThrottling();
        using var server = GameProcess.Start(Waiting() with { FullSpeedInBackground = true }, job);
        Assert.True(server.FullSpeedInBackground);
        server.Terminate();
    }

    [Fact]
    public void AServerStartsAboveNormalPriorityAndOtherGamesInheritTheLaunchers()
    {
        using var job = new JobObject();
        using var plain = GameProcess.Start(Waiting(), job);
        using var server = GameProcess.Start(Waiting() with { FullSpeedInBackground = true }, job);
        try
        {
            using (var process = System.Diagnostics.Process.GetProcessById(plain.Id))
            {
                // A game that isn't a server keeps the priority it inherits from the launcher (CI runners start tests BelowNormal).
                using var launcher = System.Diagnostics.Process.GetCurrentProcess();
                Assert.Equal(launcher.PriorityClass, process.PriorityClass);
            }

            using (var process = System.Diagnostics.Process.GetProcessById(server.Id))
            {
                Assert.Equal(System.Diagnostics.ProcessPriorityClass.AboveNormal, process.PriorityClass);
            }
        }
        finally
        {
            plain.Terminate();
            server.Terminate();
        }
    }

    [Fact]
    public async Task AConsoleHostIsFoundUnderItsProcessAndGetsTheServersTreatment()
    {
        // CREATE_NO_WINDOW gives cmd a console of its own, hosted by a conhost.exe started under it, as UE's -log
        // console is under the server.
        using var cmd = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Cmd, "/c ping -n 30 127.0.0.1 >nul")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        try
        {
            IReadOnlyList<int> hosts = [];
            for (var attempt = 0; attempt < 40 && hosts.Count == 0; ++attempt)
            {
                hosts = ProcessPower.ConsoleHostsOf(cmd.Id);
                if (hosts.Count == 0)
                {
                    await Task.Delay(50, TestContext.Current.CancellationToken);
                }
            }

            var host = Assert.Single(hosts);
            SkipWithoutPowerThrottling();
            Assert.True(ProcessPower.TuneLikeServer(host));
            using var conhost = System.Diagnostics.Process.GetProcessById(host);
            Assert.Equal(System.Diagnostics.ProcessPriorityClass.AboveNormal, conhost.PriorityClass);
        }
        finally
        {
            cmd.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public void AServerKeepsThePcAwakeUntilItsRequestIsCleared()
    {
        var request = PowerRequest.KeepSystemAwake("Core-Launcher test");
        Assert.NotNull(request);
        request.Dispose();
        request.Dispose();
    }

    [Fact]
    public void DisposingAProcessAsItExitsWaitsForItsExitCallback()
    {
        // The exit callback runs on a pool thread just as Dispose closes the handle it reads; unguarded, that was an
        // unhandled exception that ended the whole test run (release run of v1.8.10).
        using var job = new JobObject();
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var process = GameProcess.Start(Waiting(), job);
            process.Terminate();
            process.Dispose();
            process.Dispose();
        }
    }

    [Fact]
    public async Task ClosingTheJobKillsItsProcesses()
    {
        var job = new JobObject();
        using var process = GameProcess.Start(Waiting(), job);
        Assert.False(process.Exited.IsCompleted);

        job.Dispose();
        await process.Exited.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AGameStartsWithoutOpenSslsShaExtensions()
    {
        // Core-Launcher #39: 4.4.2 crashed at exe+0x14FA3 four seconds in.
        var file = Path.GetTempFileName();
        try
        {
            using var job = new JobObject();
            using var process = GameProcess.Start(new GameLaunch(Cmd, $"/c set > \"{file}\"", [], StartMinimized: true), job);
            Assert.Equal(0u, await process.Exited.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

            var variables = await File.ReadAllLinesAsync(file, TestContext.Current.CancellationToken);
            var expected = Environment.GetEnvironmentVariable(GameProcess.OpenSslVariable) ?? GameProcess.OpenSslWithoutShaExtensions;
            Assert.Contains($"{GameProcess.OpenSslVariable}={expected}", variables);
            Assert.Contains(variables, line => line.StartsWith("SystemRoot=", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void TheEnvironmentBlockKeepsAValueTheUserSet()
    {
        Assert.Equal("A=1\0OPENSSL_ia32cap=:~0x20000000\0Path=x\0\0", GameProcess.EnvironmentBlock(new Hashtable { ["Path"] = "x", ["A"] = "1" }));
        Assert.Equal("openssl_IA32cap=~0x1\0\0".ToUpperInvariant(), GameProcess.EnvironmentBlock(new Hashtable { ["openssl_IA32cap"] = "~0x1" }).ToUpperInvariant());
    }

    [Fact]
    public void AMissingExecutableThrows()
    {
        using var job = new JobObject();
        Assert.ThrowsAny<System.ComponentModel.Win32Exception>(() => GameProcess.Start(new GameLaunch(Path.Combine(System32, "missing-game.exe"), "", [], false), job));
    }

    [Fact]
    public void PeCheckAcceptsOnlyX64ImagesOfTheRightKind()
    {
        Assert.Null(PeImage.CheckX64(Path.Combine(System32, "kernel32.dll"), dll: true));
        Assert.Null(PeImage.CheckX64(Cmd, dll: false));
        Assert.Contains("isn't a DLL", PeImage.CheckX64(Cmd, dll: true));
        Assert.Contains("is a DLL", PeImage.CheckX64(Path.Combine(System32, "kernel32.dll"), dll: false));
        Assert.Contains("isn't x64 (machine 0x014C)", PeImage.CheckX64(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "kernel32.dll"), dll: true));
        Assert.Contains("doesn't exist", PeImage.CheckX64(Path.Combine(System32, "missing.dll"), dll: true));

        using var folder = new TempFolder();
        File.WriteAllText(folder.Combine("Core.dll"), "not a DLL");
        Assert.Contains("isn't a Windows image", PeImage.CheckX64(folder.Combine("Core.dll"), dll: true));
    }
}
