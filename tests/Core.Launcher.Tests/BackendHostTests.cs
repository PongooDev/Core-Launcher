using System.Net.Sockets;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Native;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

public sealed class BackendHostTests
{
    /// <summary>GitHub with a Core-Backend whose npm install never ends.</summary>
    private sealed class StuckInstall(byte[] archive) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = request.RequestUri!.AbsolutePath.EndsWith("/releases/latest", StringComparison.Ordinal)
                    ? new StringContent("""{"tag_name":"v9.9.9"}""")
                    : new ByteArrayContent(archive),
            });
    }

    [Fact]
    public async Task ClosingTheLauncherEndsAnInstallThatNothingElseCanStop()
    {
        var node = NodeOnPath() ?? "";
        if (node.Length == 0)
        {
            Assert.Skip("Node.js isn't on the PATH");
        }

        using var folder = new TempFolder();
        using var zip = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in new[]
            {
                ("backend/src/main.js", ""),
                ("backend/package.json", """{"name":"stuck","version":"1.0.0","scripts":{"preinstall":"node stuck.js"}}"""),
                ("backend/stuck.js", "require('fs').writeFileSync('pid.txt', process.pid + '.'); setTimeout(() => {}, 60000);"),
            })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        var paths = new LauncherPaths(folder.Combine("Launcher"));
        Directory.CreateDirectory(paths.Runtime);
        File.WriteAllText(Path.Combine(paths.Runtime, "node.json"), System.Text.Json.JsonSerializer.Serialize(new { Version = "v0.0.0", Folder = Path.GetDirectoryName(node) }));
        var host = new LauncherHost(paths, new HttpClient(new StuckInstall(zip.ToArray())));
        var settings = SettingsStore.Clone(host.Settings);
        settings.Dlls.Source = DllSource.Local;
        host.SaveSettings(settings);

        var install = host.UpdateComponentsAsync(null, checkLauncher: false, CancellationToken.None);
        var pidFile = Path.Combine(paths.BackendVersions, "v9.9.9.staging", "pid.txt");
        var pid = "";
        for (var wait = 0; wait < 300 && !pid.EndsWith('.') && !install.IsCompleted; wait++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            pid = File.Exists(pidFile) ? Hosting.Logging.CoreLogFiles.ReadShared(pidFile) ?? "" : "";
        }

        Assert.EndsWith(".", pid);
        using var npm = System.Diagnostics.Process.GetProcessById(int.Parse(pid.TrimEnd('.')));
        try
        {
            await host.DisposeAsync();
            Assert.True(npm.WaitForExit(5000), "npm runs on");
            Assert.False(await install);
        }
        finally
        {
            if (!npm.HasExited)
            {
                npm.Kill(true);
            }
        }
    }

    private static BackendTarget Folder(string folder) => new(true, "node", folder, Path.Combine(folder, "data"), 5595);

    [Fact]
    public void ValidateExplainsWhatIsMissing()
    {
        using var folder = new TempFolder();
        Assert.Contains("isn't set", BackendHost.Validate(Folder("")));
        Assert.Contains("no src\\main.js", BackendHost.Validate(Folder(folder.Path)));

        Directory.CreateDirectory(folder.Combine("src"));
        File.WriteAllText(folder.Combine("src", "main.js"), "");
        Assert.Contains("run npm install", BackendHost.Validate(Folder(folder.Path)));

        Directory.CreateDirectory(folder.Combine("node_modules"));
        Assert.Null(BackendHost.Validate(Folder(folder.Path)));
        Assert.Equal("not installed", BackendHost.Validate(Folder(folder.Path) with { Problem = "not installed" }));
    }

    [Fact]
    public async Task TargetsFollowTheBackendSource()
    {
        using var folder = new TempFolder();
        var host = new LauncherHost(new LauncherPaths(folder.Combine("Launcher")));
        try
        {
            var external = host.TargetFor(new BackendSettings { Source = BackendSource.External, Port = 6000 });
            Assert.False(external.Start);
            Assert.Equal(6000, external.Port);

            var local = host.TargetFor(new BackendSettings { Source = BackendSource.Folder, Folder = @"C:\Core-Backend", Node = @"C:\node\node.exe" });
            Assert.Equal((true, @"C:\node\node.exe", @"C:\Core-Backend", @"C:\Core-Backend\data"), (local.Start, local.Node, local.Folder, local.DataFolder));
            Assert.Equal(@"D:\Data", host.TargetFor(new BackendSettings { Source = BackendSource.Folder, Folder = @"C:\Core-Backend", DataFolder = @"D:\Data" }).DataFolder);

            var managed = host.TargetFor(new BackendSettings());
            Assert.Contains("isn't installed yet", managed.Problem);
        }
        finally
        {
            await host.DisposeAsync();
        }
    }

    [Fact]
    public async Task AGitHubThatNeverAnswersHoldsTheStartOnlyForAMomentAndIsAskedAgain()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var release = Directory.CreateDirectory(Path.Combine(paths.ReleaseDlls, "build-1")).FullName;
        File.WriteAllText(Path.Combine(release, "Core.dll"), "MZ");
        File.WriteAllText(Path.Combine(release, "release.json"), """{"Tag":"build-1","PublishedAt":"2026-10-20T10:00:00Z","Assets":["Core.dll"]}""");
        var silent = new Silent();
        var host = new LauncherHost(paths, new HttpClient(silent)) { StartPatience = TimeSpan.FromMilliseconds(300) };
        try
        {
            var settings = SettingsStore.Clone(host.Settings);
            settings.Backend.Source = BackendSource.External;
            settings.Backend.Port = 1;
            host.SaveSettings(settings);

            host.CheckForUpdates(startBackend: true);
            Assert.True(host.CheckingForUpdates);
            for (var wait = 0; wait < 200 && (host.CheckingForUpdates || silent.Asked < 4); wait++)
            {
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }

            Assert.False(host.CheckingForUpdates);
            Assert.Equal("build-1", host.Dlls.ReleaseTag);
            Assert.True(host.Backend.Running);
            Assert.Equal(4, silent.Asked); // the launcher's and the DLLs' release, side by side, then both again
        }
        finally
        {
            await host.DisposeAsync();
        }
    }

    private sealed class Silent : HttpMessageHandler
    {
        private int _asked;

        public int Asked => Volatile.Read(ref _asked);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _asked);
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    [Fact]
    public async Task ABackendInstalledAfterItsStartFailedIsStartedByCheckForUpdates()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var host = new LauncherHost(paths);
        try
        {
            host.StartBackend();
            Assert.True(await WaitForAsync(() => !host.Backend.Running, TimeSpan.FromSeconds(10)));
            Assert.Contains("isn't installed yet", host.Backend.Error);
            Assert.False(host.BackendInstalledSinceItFailed);

            Directory.CreateDirectory(Path.Combine(paths.Runtime, "node"));
            File.WriteAllText(Path.Combine(paths.Runtime, "node", "node.exe"), "");
            File.WriteAllText(Path.Combine(paths.Runtime, "node.json"), """{"Version":"v24.22.0","Folder":"node"}""");
            var version = Path.Combine(paths.BackendVersions, "v1");
            Directory.CreateDirectory(Path.Combine(version, "src"));
            Directory.CreateDirectory(Path.Combine(version, "node_modules"));
            File.WriteAllText(Path.Combine(version, "src", "main.js"), "");
            File.WriteAllText(Path.Combine(paths.Backend, "installed.json"), """{"Id":"v1","Folder":"v1"}""");

            Assert.True(host.BackendInstalledSinceItFailed);
        }
        finally
        {
            await host.DisposeAsync();
        }
    }

    [Fact]
    public async Task TheAdminPanelFollowsABackendThatIsAlreadyRunning()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        using var job = new JobObject();
        using var output = new LogChannel("Backend");
        using var log = new LogChannel("Launcher");
        var host = new BackendHost(job, output, log);
        Assert.Null(host.AdminPanelUrl);

        host.Configure(BackendTarget.Running(port));
        host.Start();
        Assert.True(await host.WaitReadyAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal($"http://127.0.0.1:{port}/admin", host.AdminPanelUrl);
        Assert.Equal($"http://127.0.0.1:{port}/register", host.RegisterUrl);
        Assert.Equal($"http://127.0.0.1:{port}/portal", host.PortalUrl);

        listener.Stop();
        await host.StopAsync();
        Assert.Null(host.AdminPanelUrl);
        Assert.Null(host.RegisterUrl);
        Assert.Null(host.PortalUrl);
    }

    /// <summary>What Node 26 prints when Core-Backend's start reads a data file a bluescreen left empty (Core-Launcher #34).</summary>
    private static readonly string[] EmptyDataFileCrash =
    [
        "file:///C:/Core-Launcher/Backend/versions/main-d302ace/src/json-file.js:7",
        "  return JSON.parse(fs.readFileSync(file, \"utf8\"));",
        "              ^",
        "SyntaxError: Unexpected end of JSON input",
        "    at JSON.parse (<anonymous>)",
        "    at readJson (file:///C:/Core-Launcher/Backend/versions/main-d302ace/src/json-file.js:7:15)",
        "    at createTokenStore (file:///C:/Core-Launcher/Backend/versions/main-d302ace/src/accounts/tokens.js:21:19)",
        "Node.js v26.15.0",
    ];

    [Fact]
    public void ExitCodeOneIsOnlyAPortProblemWhenTheBackendSaysSo()
    {
        var taken = BackendHost.StartFailure(5595, ["[18:25:12.250] [Core] Port 5595 is already in use"], "node.exe (pid 4242)");
        Assert.Equal("Port 5595 is already in use by node.exe (pid 4242). If Core-Backend is already running, choose \"Already running\" in Settings → Backend.", taken);
        Assert.Equal(BackendStartFailure.PortInUse, BackendHost.StartFailureKind(["listen EADDRINUSE: address already in use 127.0.0.1:5595"]));

        var reserved = BackendHost.StartFailure(5595, ["[18:25:12.250] [Core] listen EACCES: permission denied 127.0.0.1:5595"]);
        Assert.Contains("reserved", reserved);
        Assert.Contains("Choose another port", reserved);
        Assert.DoesNotContain("already in use", reserved);

        Assert.Equal(BackendStartFailure.Crashed, BackendHost.StartFailureKind(["[18:25:12.250] [Core] Couldn't start: EACCES: permission denied, open 'C:/Backend/data/bans.json'"]));

        var crashed = BackendHost.StartFailure(5595, EmptyDataFileCrash);
        Assert.Equal("Core-Backend stopped while starting: SyntaxError: Unexpected end of JSON input. Logs → Backend has the rest.", crashed);
        Assert.DoesNotContain("already in use", crashed);

        Assert.Equal("Core-Backend stopped while starting: Couldn't read data\\tokens.json. Logs → Backend has the rest.",
            BackendHost.StartFailure(5595, ["[18:25:12.250] [Core] Couldn't read data\\tokens.json."]));
        Assert.Contains("exit code 1", BackendHost.StartFailure(5595, []));

        // Core-Backend's own line for it, with the stack frames it prints after it.
        Assert.Equal(@"Core-Backend stopped while starting: C:\Backend\data\accounts\a\account.json is damaged and can't be read (it is empty). Logs → Backend has the rest.",
            BackendHost.StartFailure(5595, [@"[18:25:12.250] [Core] Couldn't start: C:\Backend\data\accounts\a\account.json is damaged and can't be read (it is empty).", "    at readJson (file:///C:/Backend/src/json-file.js:19:11)"]));
    }

    /// <summary>What Node prints when a file of the backend's code is gone.</summary>
    private static readonly string[] MissingFileCrash =
    [
        "node:internal/modules/esm/resolve:274",
        "    throw new ERR_MODULE_NOT_FOUND(",
        "Error [ERR_MODULE_NOT_FOUND]: Cannot find module 'C:\\Core\\src\\log.js' imported from C:\\Core\\src\\main.js",
        "    at finalizeResolution (node:internal/modules/esm/resolve:274:11) {",
        "  code: 'ERR_MODULE_NOT_FOUND'",
        "}",
        "Node.js v24.22.0",
    ];

    [Fact]
    public void DamagedCodeIsToldApartFromADamagedDataFile()
    {
        Assert.True(BackendHost.IsCodeDamaged(MissingFileCrash));
        Assert.True(BackendHost.IsCodeDamaged(["SyntaxError: Invalid or unexpected token"]));
        Assert.True(BackendHost.IsCodeDamaged(["SyntaxError: The requested module './log.js' does not provide an export named 'log'"]));
        Assert.False(BackendHost.IsCodeDamaged(EmptyDataFileCrash));
        Assert.Contains("Cannot find module", BackendHost.StartFailure(5595, MissingFileCrash));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyTheLaunchersOwnBackendIsRepaired(bool managed)
    {
        var node = NodeOnPath() ?? "";
        if (node.Length == 0)
        {
            Assert.Skip("node.exe isn't on PATH");
        }

        using var backend = FakeBackend("require('./gone.js');\n");
        using var job = new JobObject();
        using var output = new LogChannel("Backend");
        using var log = new LogChannel("Launcher");
        var host = new BackendHost(job, output, log);
        host.Configure(new BackendTarget(true, node, backend.Path, backend.Combine("data"), 5711) { Managed = managed });
        host.Start();
        Assert.True(await WaitForAsync(() => !host.Running, TimeSpan.FromSeconds(30)), string.Join('\n', log.Snapshot()));

        Assert.Equal(BackendState.Failed, host.State);
        Assert.Equal(managed, host.NeedsRepair);
        Assert.Equal(managed, host.Error!.Contains("Try again downloads them again", StringComparison.Ordinal));
    }

    private static string? NodeOnPath() => (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(folder => Path.Combine(folder.Trim('"'), "node.exe"))
        .FirstOrDefault(File.Exists);

    /// <summary>A stand-in Core-Backend folder whose src\main.js is <paramref name="script"/>.</summary>
    private static TempFolder FakeBackend(string script)
    {
        var folder = new TempFolder();
        Directory.CreateDirectory(folder.Combine("src"));
        Directory.CreateDirectory(folder.Combine("node_modules"));
        File.WriteAllText(folder.Combine("src", "main.js"), script);
        return folder;
    }

    private static async Task<bool> WaitForAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        return true;
    }

    [Fact]
    public async Task ABackendThatCrashesWhileStartingIsNotReportedAsAPortInUse()
    {
        var node = NodeOnPath() ?? "";
        if (node.Length == 0)
        {
            Assert.Skip("node.exe isn't on PATH");
        }

        // What main.js does when a data file is empty: the JSON.parse throws during start and Node exits with code 1.
        using var backend = FakeBackend("JSON.parse(\"\");\n");
        using var job = new JobObject();
        using var output = new LogChannel("Backend");
        using var log = new LogChannel("Launcher");
        var host = new BackendHost(job, output, log);
        host.Configure(new BackendTarget(true, node, backend.Path, backend.Combine("data"), 5711));
        host.Start();
        Assert.True(await WaitForAsync(() => !host.Running, TimeSpan.FromSeconds(30)), string.Join('\n', log.Snapshot()));

        Assert.Equal(BackendState.Failed, host.State);
        Assert.DoesNotContain("already in use", host.Error);
        Assert.StartsWith("Core-Backend stopped while starting: SyntaxError: Unexpected end of JSON input", host.Error);
        Assert.Null(host.PortHolder);
    }

    [Fact]
    public async Task AStartAfterAFailureIsWaitedForInsteadOfReportingTheOldFailure()
    {
        using var job = new JobObject();
        using var output = new LogChannel("Backend");
        using var log = new LogChannel("Launcher");
        await using var host = new BackendHost(job, output, log);
        host.Configure(new BackendTarget(true, "", "", "", 5711, "Core-Backend isn't installed yet"));
        host.Start();
        Assert.True(await WaitForAsync(() => !host.Running, TimeSpan.FromSeconds(10)));
        Assert.Equal(BackendState.Failed, host.State);

        using var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        host.Configure(BackendTarget.Running(((System.Net.IPEndPoint)listener.LocalEndpoint).Port));
        host.Start();

        Assert.True(await host.WaitReadyAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), host.Error);
        Assert.Null(host.Error);
    }

    [Fact]
    public async Task ABackendWithoutANodePathFailsWithTheReasonAndCanStillBeStopped()
    {
        using var backend = FakeBackend("");
        using var job = new JobObject();
        using var output = new LogChannel("Backend");
        using var log = new LogChannel("Launcher");
        var host = new BackendHost(job, output, log);
        host.Configure(new BackendTarget(true, "", backend.Path, backend.Combine("data"), 5711));
        host.Start();
        Assert.True(await WaitForAsync(() => !host.Running, TimeSpan.FromSeconds(10)));

        Assert.Equal(BackendState.Failed, host.State);
        Assert.Contains("Node.js isn't set", host.Error);
        await host.StopAsync();
        await host.DisposeAsync();
    }

    [Fact]
    public async Task APortInUseNamesTheProgramListeningOnIt()
    {
        var node = NodeOnPath() ?? "";
        if (node.Length == 0)
        {
            Assert.Skip("node.exe isn't on PATH");
        }

        TcpListener? listener = null;
        for (var port = 5711; port <= 5799 && listener is null; ++port)
        {
            try
            {
                listener = new TcpListener(System.Net.IPAddress.Loopback, port);
                listener.Start();
            }
            catch (SocketException)
            {
                listener = null;
            }
        }

        Assert.NotNull(listener);
        try
        {
            var taken = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            using var backend = FakeBackend($"console.log(\"[18:25:12.250] [Core] Port {taken} is already in use\");\nprocess.exit(1);\n");
            using var job = new JobObject();
            using var output = new LogChannel("Backend");
            using var log = new LogChannel("Launcher");
            var host = new BackendHost(job, output, log);
            host.Configure(new BackendTarget(true, node, backend.Path, backend.Combine("data"), taken));
            host.Start();
            Assert.True(await WaitForAsync(() => !host.Running, TimeSpan.FromSeconds(30)), string.Join('\n', log.Snapshot()));

            Assert.Equal(BackendState.Failed, host.State);
            Assert.Contains($"(pid {Environment.ProcessId})", host.PortHolder);
            Assert.Contains($"Port {taken} is already in use by {host.PortHolder}.", host.Error);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task ABackendThatExitsWithCodeOneAfterListeningIsRestarted()
    {
        var node = NodeOnPath() ?? "";
        if (node.Length == 0)
        {
            Assert.Skip("node.exe isn't on PATH");
        }

        // An uncaught error in a running backend also exits with code 1; it was listening, so the port was fine.
        using var backend = FakeBackend("console.log(\"[18:25:12.250] [Core] Listening on port 5711\");\nsetTimeout(() => { throw new Error(\"boom\"); }, 200);\n");
        using var job = new JobObject();
        using var output = new LogChannel("Backend");
        using var log = new LogChannel("Launcher");
        var host = new BackendHost(job, output, log);
        host.Configure(new BackendTarget(true, node, backend.Path, backend.Combine("data"), 5711));
        host.Start();
        try
        {
            Assert.True(await WaitForAsync(() => log.Snapshot().Any(line => line.Contains("Backend exited with code 1; restarting", StringComparison.Ordinal)), TimeSpan.FromSeconds(30)),
                string.Join('\n', log.Snapshot()));
            Assert.NotEqual(BackendState.Failed, host.State);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    /// <summary>Runs the real Core-Backend from CORE_BACKEND_DIR on a free port with a throwaway data folder.</summary>
    [Fact]
    public async Task StartsTheRealBackendAndStopsIt()
    {
        var backendFolder = Environment.GetEnvironmentVariable("CORE_BACKEND_DIR");
        if (string.IsNullOrEmpty(backendFolder))
        {
            Assert.Skip("Set CORE_BACKEND_DIR to a Core-Backend checkout to run this");
        }

        using var data = new TempFolder();
        using var job = new JobObject();
        using var output = new LogChannel("Backend");
        using var log = new LogChannel("Launcher");
        var host = new BackendHost(job, output, log);
        host.Configure(new BackendTarget(true, "node", backendFolder, data.Path, 0));

        host.Start();
        Assert.True(await host.WaitReadyAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), string.Join('\n', log.Snapshot().Concat(output.Snapshot())));
        Assert.True(host.Port > 0);
        Assert.NotNull(host.ProcessId);
        Assert.DoesNotContain(log.Snapshot(), line => line.Contains("Windows refused", StringComparison.Ordinal));
        using (var node = System.Diagnostics.Process.GetProcessById(host.ProcessId!.Value))
        {
            Assert.Equal(System.Diagnostics.ProcessPriorityClass.AboveNormal, node.PriorityClass);
        }


        using (var client = new TcpClient())
        {
            await client.ConnectAsync("127.0.0.1", host.Port!.Value, TestContext.Current.CancellationToken);
        }

        Assert.Equal($"http://127.0.0.1:{host.Port}/admin", host.AdminPanelUrl);
        using (var http = new HttpClient())
        {
            using var panel = await http.GetAsync(host.AdminPanelUrl, TestContext.Current.CancellationToken);
            Assert.True(panel.IsSuccessStatusCode, $"GET {host.AdminPanelUrl} answered {(int)panel.StatusCode}");
        }

        // What a friend's launcher checks before playing on it.
        using (var http = RemoteBackendCheck.CreateHttpClient())
        {
            var status = await RemoteBackendCheck.CheckAsync(http, BackendEndpoint.Local(host.Port!.Value), TestContext.Current.CancellationToken);
            Assert.True(status.Reachable, status.Message);
            Assert.NotNull(status.Version);
        }

        await host.StopAsync();
        Assert.Equal(BackendState.Stopped, host.State);
        Assert.Null(host.ProcessId);
        TestContext.Current.SendDiagnosticMessage(string.Join('\n', log.Snapshot()));
    }
}
