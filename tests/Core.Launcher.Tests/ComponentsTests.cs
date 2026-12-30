using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Native;
using Core.Server.Cli.Hosting;

namespace Core.Launcher.Tests;

public sealed class ComponentsTests
{
    private const string NodeIndex = """
        [
          {"version":"v26.12.0","files":["win-x64-zip","linux-x64"],"lts":false},
          {"version":"v24.22.0","files":["linux-x64","win-x64-zip","win-x64-msi"],"lts":"Krypton"},
          {"version":"v24.21.0","files":["win-x64-zip"],"lts":"Krypton"},
          {"version":"v22.30.0","files":["win-x64-zip"],"lts":"Jod"}
        ]
        """;

    [Fact]
    public void PicksTheNewestLtsWithAWindowsZip()
    {
        var release = NodeRuntime.PickRelease(NodeIndex, 22)!;
        Assert.Equal("v24.22.0", release.Version);
        Assert.Equal("node-v24.22.0-win-x64.zip", release.ArchiveName);
        Assert.Equal("https://nodejs.org/dist/v24.22.0/node-v24.22.0-win-x64.zip", release.ArchiveUrl);
        Assert.Equal("https://nodejs.org/dist/v24.22.0/SHASUMS256.txt", release.ChecksumsUrl);
        Assert.Null(NodeRuntime.PickRelease(NodeIndex, 30));
    }

    [Fact]
    public void FindsAFilesChecksum()
    {
        const string sums = "aaaa  node-v24.22.0-x64.msi\nBBBB  node-v24.22.0-win-x64.zip\ncccc  node-v24.22.0-win-x64.7z\n";
        Assert.Equal("bbbb", NodeRuntime.ChecksumFor(sums, "node-v24.22.0-win-x64.zip"));
        Assert.Null(NodeRuntime.ChecksumFor(sums, "node-v24.22.0-win-arm64.zip"));
    }

    [Fact]
    public void ExtractsWithoutTheArchivesTopFolder()
    {
        using var folder = new TempFolder();
        var wrapped = Zip(folder.Combine("wrapped.zip"), ("PongooDev-Core-Backend-12bd046/src/main.js", "main"), ("PongooDev-Core-Backend-12bd046/package.json", "{}"));
        Downloads.ExtractWithoutTopFolder(wrapped, folder.Combine("wrapped"));
        Assert.Equal("main", File.ReadAllText(folder.Combine("wrapped", "src", "main.js")));

        var flat = Zip(folder.Combine("flat.zip"), ("a.txt", "a"), ("b/c.txt", "c"));
        Downloads.ExtractWithoutTopFolder(flat, folder.Combine("flat"));
        Assert.True(File.Exists(folder.Combine("flat", "a.txt")));
        Assert.True(File.Exists(folder.Combine("flat", "b", "c.txt")));

        var escaping = Zip(folder.Combine("escaping.zip"), ("top/../../evil.txt", "x"));
        Assert.Throws<InvalidDataException>(() => Downloads.ExtractWithoutTopFolder(escaping, folder.Combine("escaping")));
        Assert.False(File.Exists(folder.Combine("evil.txt")));
    }

    [Theory]
    [InlineData("v0.1.0", "0.1.0")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("v2.0", "2.0.0")]
    [InlineData("v1.4.0-beta.2", "1.4.0")]
    public void ParsesReleaseTags(string tag, string version)
    {
        Assert.Equal(Version.Parse(version), LauncherUpdater.ParseVersion(tag));
    }

    [Fact]
    public void UnversionedTagsAreIgnored()
    {
        Assert.Null(LauncherUpdater.ParseVersion("latest"));
    }

    [Fact]
    public async Task OffersOnlyANewerReleaseWithTheExe()
    {
        var github = Github(new Routes
        {
            ["https://api.github.com/repos/PongooDev/Core-Launcher/releases/latest"] = Json(Release("v0.2.0", ("CoreLauncher.exe", "exe"))),
        });

        Assert.Equal("v0.2.0", (await new LauncherUpdater(github, new Version(0, 1, 0), null, _ => { }).CheckAsync(TestContext.Current.CancellationToken))?.Tag);
        Assert.Null(await new LauncherUpdater(github, new Version(0, 2, 0), null, _ => { }).CheckAsync(TestContext.Current.CancellationToken));

        var withoutExe = Github(new Routes
        {
            ["https://api.github.com/repos/PongooDev/Core-Launcher/releases/latest"] = Json(Release("v0.3.0", ("Source.zip", "zip"))),
        });
        Assert.Null(await new LauncherUpdater(withoutExe, new Version(0, 1, 0), null, _ => { }).CheckAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InstallsTheNewExeInPlaceOfTheRunningOne()
    {
        using var folder = new TempFolder();
        var executable = folder.Combine("CoreLauncher.exe");
        File.WriteAllText(executable, "old");
        var github = Github(new Routes
        {
            ["https://api.github.com/repos/PongooDev/Core-Launcher/releases/latest"] = Json(Release("v0.2.0", ("CoreLauncher.exe", "new"))),
            ["https://example.test/CoreLauncher.exe"] = Text("new"),
        });
        var updater = new LauncherUpdater(github, new Version(0, 1, 0), executable, _ => { });

        var release = await updater.CheckAsync(TestContext.Current.CancellationToken);
        await updater.InstallAsync(release!, null, TestContext.Current.CancellationToken);

        Assert.Equal("new", File.ReadAllText(executable));
        Assert.Equal("old", File.ReadAllText(executable + ".old"));
        LauncherUpdater.CleanUp(executable);
        Assert.False(File.Exists(executable + ".old"));
    }

    [Fact]
    public async Task AnUpdateFetchedAheadIsInstalledWithoutAnotherDownloadUnlessItWasChanged()
    {
        using var folder = new TempFolder();
        var executable = folder.Combine("CoreLauncher.exe");
        File.WriteAllText(executable, "old");
        var downloads = 0;
        var updater = new LauncherUpdater(Github(new Routes
        {
            ["https://api.github.com/repos/PongooDev/Core-Launcher/releases/latest"] = Json(Release("v0.2.0", ("CoreLauncher.exe", "new"))),
            ["https://example.test/CoreLauncher.exe"] = () =>
            {
                downloads++;
                return Text("new")();
            },
        }), new Version(0, 1, 0), executable, _ => { });
        var release = await updater.CheckAsync(TestContext.Current.CancellationToken);

        await updater.PrepareAsync(release!, null, TestContext.Current.CancellationToken);
        LauncherUpdater.CleanUp(executable); // a restart in between keeps it
        Assert.Equal("old", File.ReadAllText(executable));
        await updater.InstallAsync(release!, null, TestContext.Current.CancellationToken);
        Assert.Equal((1, "new"), (downloads, File.ReadAllText(executable)));

        await updater.PrepareAsync(release!, null, TestContext.Current.CancellationToken);
        File.WriteAllText(executable + ".new", "bad");
        await updater.InstallAsync(release!, null, TestContext.Current.CancellationToken);
        Assert.Equal((3, "new"), (downloads, File.ReadAllText(executable)));
    }

    [Fact]
    public async Task AnInstallTakesOverAnUpdateThatIsStillBeingFetchedAhead()
    {
        using var folder = new TempFolder();
        var executable = folder.Combine("CoreLauncher.exe");
        File.WriteAllText(executable, "old");
        var http = new FirstHangs();
        var updater = new LauncherUpdater(new GitHubClient(new HttpClient(http)), new Version(0, 1, 0), executable, _ => { });
        var release = new Release("v0.2.0", DateTimeOffset.UtcNow, [new ReleaseAsset("CoreLauncher.exe", 3, null, "https://example.test/CoreLauncher.exe")]);

        var ahead = updater.PrepareAsync(release, null, TestContext.Current.CancellationToken);
        await http.Asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        await updater.InstallAsync(release, null, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ahead);
        Assert.Equal("new", File.ReadAllText(executable));
    }

    private sealed class FirstHangs : HttpMessageHandler
    {
        public TaskCompletionSource Asked { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Asked.TrySetResult())
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("new") };
        }
    }

    [Fact]
    public async Task TheServerHosterUpdatesFromItsOwnAssetAndRefusesAPartialDownload()
    {
        using var folder = new TempFolder();
        var executable = folder.Combine("CoreServerHost.exe");
        File.WriteAllText(executable, "old");
        var routes = new Routes
        {
            ["https://api.github.com/repos/PongooDev/Core-Launcher/releases/latest"] = Json(Release("v1.0.30", ("CoreLauncher.exe", "gui"), ("CoreServerHost.exe", "cli-new"))),
            ["https://example.test/CoreServerHost.exe"] = Text("cli-new"),
        };
        var updater = new LauncherUpdater(Github(routes), new Version(1, 0, 22), executable, _ => { }, SelfUpdate.AssetName);

        var release = await updater.CheckAsync(TestContext.Current.CancellationToken);
        Assert.Equal("v1.0.30", release?.Tag);

        routes["https://example.test/CoreServerHost.exe"] = Text("cli-ne");
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.InstallAsync(release!, null, TestContext.Current.CancellationToken));
        Assert.Equal("old", File.ReadAllText(executable));

        routes["https://example.test/CoreServerHost.exe"] = Text("cli-new");
        await updater.InstallAsync(release!, null, TestContext.Current.CancellationToken);
        Assert.Equal("cli-new", File.ReadAllText(executable));

        var withoutCli = Github(new Routes
        {
            ["https://api.github.com/repos/PongooDev/Core-Launcher/releases/latest"] = Json(Release("v1.0.30", ("CoreLauncher.exe", "gui"))),
        });
        Assert.Null(await new LauncherUpdater(withoutCli, new Version(1, 0, 22), executable, _ => { }, SelfUpdate.AssetName).CheckAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false, true, false, true, UpdateAction.None)]
    [InlineData(true, true, false, true, UpdateAction.Install)]
    [InlineData(true, false, false, true, UpdateAction.LogOnly)]
    [InlineData(true, true, true, true, UpdateAction.LogOnly)]
    [InlineData(true, true, false, false, UpdateAction.LogOnly)]
    public void DecidesWhetherToInstallOnlyLogOrDoNothing(bool available, bool autoUpdates, bool alreadyUpdated, bool canReplace, UpdateAction expected)
    {
        Assert.Equal(expected, SelfUpdate.Decide(available, autoUpdates, alreadyUpdated, canReplace));
    }

    [Theory]
    [InlineData("v1.0.23", "1.0.22", true)]
    [InlineData("v1.0.22", "1.0.22", false)]
    [InlineData("v1.0.9", "1.0.22", false)]
    [InlineData("v1.1.0", "1.0.22", true)]
    [InlineData("v1.0.23-beta", "1.0.22", true)]
    public void ComparesReleaseTagsToTheRunningVersion(string tag, string running, bool newer)
    {
        Assert.Equal(newer, LauncherUpdater.ParseVersion(tag)! > Version.Parse(running));
    }

    [Fact]
    public async Task AGitHubThatNeverAnswersFailsTheCheckInsteadOfHoldingItForTenMinutes()
    {
        var github = new GitHubClient(new HttpClient(new Silent()) { Timeout = TimeSpan.FromMinutes(10) }, TimeSpan.FromMilliseconds(100));

        // The type every caller of a check already handles by going on with what is installed.
        var exception = await Assert.ThrowsAsync<NoAnswerException>(() => github.LatestReleaseAsync("o/r", TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        Assert.Contains("api.github.com didn't answer", exception.Message);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => github.LatestReleaseAsync("o/r", new CancellationToken(true)));
    }

    private sealed class Silent : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    [Fact]
    public async Task BackendComesFromTheLatestReleaseOrTheDefaultBranch()
    {
        var released = new BackendPackage(new LauncherPaths("unused"), Github(new Routes
        {
            ["https://api.github.com/repos/PongooDev/Core-Backend/releases/latest"] = Json(Release("v1.0.0")),
        }), null!, _ => { });
        var version = await released.LatestAsync("PongooDev/Core-Backend", TestContext.Current.CancellationToken);
        Assert.Equal(("v1.0.0", "https://github.com/PongooDev/Core-Backend/archive/v1.0.0.zip"), (version.Id, version.ArchiveUrl));

        var unreleased = new BackendPackage(new LauncherPaths("unused"), Github(new Routes
        {
            ["https://api.github.com/repos/PongooDev/Core-Backend"] = Json("""{"default_branch":"main"}"""),
            ["https://api.github.com/repos/PongooDev/Core-Backend/commits/HEAD"] = Text("12bd0461bcb4d79a4e20496b2eec40495b383e97"),
        }), null!, _ => { });
        version = await unreleased.LatestAsync("PongooDev/Core-Backend", TestContext.Current.CancellationToken);
        Assert.Equal(("main-12bd046", "https://github.com/PongooDev/Core-Backend/archive/12bd0461bcb4d79a4e20496b2eec40495b383e97.zip"), (version.Id, version.ArchiveUrl));
    }

    [Fact]
    public async Task InstallsNodeAndTheBackendThenSkipsAnUpToDateOne()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var nodeZip = File.ReadAllBytes(Zip(folder.Combine("node.zip"), ("node-v24.22.0-win-x64/node.exe", "node"), ("node-v24.22.0-win-x64/node_modules/npm/bin/npm-cli.js", "npm")));
        var backendZip = File.ReadAllBytes(Zip(folder.Combine("backend.zip"),
            ("PongooDev-Core-Backend-abc/src/main.js", "main"), ("PongooDev-Core-Backend-abc/package.json", "{}"), ("PongooDev-Core-Backend-abc/node_modules/express/index.js", "express")));
        var routes = new Routes
        {
            ["https://nodejs.org/dist/index.json"] = Json(NodeIndex),
            ["https://nodejs.org/dist/v24.22.0/SHASUMS256.txt"] = Text($"{Convert.ToHexStringLower(SHA256.HashData(nodeZip))}  node-v24.22.0-win-x64.zip\n"),
            ["https://nodejs.org/dist/v24.22.0/node-v24.22.0-win-x64.zip"] = Bytes(nodeZip),
            ["https://api.github.com/repos/PongooDev/Core-Backend/releases/latest"] = Json(Release("v1.0.0")),
            ["https://github.com/PongooDev/Core-Backend/archive/v1.0.0.zip"] = Bytes(backendZip),
        };
        var github = Github(routes);
        var node = new NodeRuntime(paths, github.Http, _ => { });
        var package = new BackendPackage(paths, github, node, _ => { });

        var installed = await package.UpdateAsync("PongooDev/Core-Backend", null, TestContext.Current.CancellationToken);

        Assert.Equal("v1.0.0", installed!.Id);
        Assert.Equal(Path.Combine(paths.BackendVersions, "v1.0.0"), installed.Folder);
        Assert.Equal("main", File.ReadAllText(Path.Combine(installed.Folder, "src", "main.js")));
        Assert.Equal(installed, package.Installed);
        Assert.Equal(Path.Combine(paths.Runtime, "node-v24.22.0-win-x64", "node.exe"), node.Executable);
        Assert.Equal("v24.22.0", node.Version);

        // Damaged files: the same version is installed again, over them.
        File.WriteAllText(Path.Combine(installed.Folder, "src", "main.js"), "");
        Assert.NotNull(await package.UpdateAsync("PongooDev/Core-Backend", null, TestContext.Current.CancellationToken, repair: true));
        Assert.Equal("main", File.ReadAllText(Path.Combine(installed.Folder, "src", "main.js")));

        routes.Remove("https://github.com/PongooDev/Core-Backend/archive/v1.0.0.zip");
        Assert.Null(await package.UpdateAsync("PongooDev/Core-Backend", null, TestContext.Current.CancellationToken));
    }

    /// <summary>A data folder the player picked inside a version's folder, or Backend\versions itself, is never deleted.</summary>
    [Theory]
    [InlineData(@"v1\data", true)]
    [InlineData("", false)]
    [InlineData(null, true)]
    public async Task AVersionFolderWithTheDataInItIsNeverReplacedOrRemoved(string? inVersions, bool refused)
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var runtime = Path.Combine(paths.Runtime, "node");
        Directory.CreateDirectory(runtime);
        File.WriteAllText(Path.Combine(runtime, "node.exe"), "node");
        File.WriteAllText(Path.Combine(paths.Runtime, "node.json"), """{"Version":"v24.22.0","Folder":"node"}""");
        var zip = File.ReadAllBytes(Zip(folder.Combine("backend.zip"), ("core/src/main.js", "main"), ("core/package.json", "{}"), ("core/node_modules/a.js", "a")));
        var routes = new Routes();
        var github = Github(routes);
        // Null: a relative data folder, which is in the version's folder the backend runs in.
        var data = inVersions is null ? "data" : Path.Combine(paths.BackendVersions, inVersions);
        var package = new BackendPackage(paths, github, new NodeRuntime(paths, github.Http, _ => { }), _ => { }, null, () => data);
        async Task Install(string tag)
        {
            routes[GitHubClient.SourceArchiveUrl("o/r", tag)] = Bytes(zip);
            await package.InstallAsync(new BackendVersion(tag, GitHubClient.SourceArchiveUrl("o/r", tag), tag), null, TestContext.Current.CancellationToken);
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        await Install("v1");
        var account = Path.Combine(Path.GetFullPath(data, Path.Combine(paths.BackendVersions, "v1")), "accounts", "a", "account.json");
        Directory.CreateDirectory(Path.GetDirectoryName(account)!);
        File.WriteAllText(account, "{}");

        if (refused)
        {
            var problem = await Assert.ThrowsAsync<InvalidOperationException>(() => Install("v1"));
            Assert.Contains("is inside", problem.Message);
        }
        else
        {
            await Install("v1");
        }

        await Install("v2");
        await Install("v3");
        await Install("v4");
        Assert.True(File.Exists(account));
    }

    [Fact]
    public async Task AFolderAnAntivirusStillReadsIsMovedOnceItIsDone()
    {
        using var folder = new TempFolder();
        var source = folder.Combine("v1.staging");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "a.js"), "a");
        var scanned = File.OpenRead(Path.Combine(source, "a.js"));
        var move = Downloads.MoveFolderAsync(source, folder.Combine("v1"), TestContext.Current.CancellationToken);
        Assert.False(move.IsCompleted);
        scanned.Dispose();
        await move;
        Assert.True(File.Exists(folder.Combine("v1", "a.js")));
    }

    [Fact]
    public async Task AFailedInstallLeavesNothingAndTheNextOneKeepsTheRunningVersion()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        // A Node.js whose npm fails at once: where.exe finds none of the arguments and exits with an error.
        var runtime = Path.Combine(paths.Runtime, "node");
        Directory.CreateDirectory(runtime);
        File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), Path.Combine(runtime, "node.exe"));
        File.WriteAllText(Path.Combine(paths.Runtime, "node.json"), """{"Version":"v24.22.0","Folder":"node"}""");
        byte[] Backend(string name, bool dependencies) => File.ReadAllBytes(Zip(folder.Combine(name + ".zip"),
            [("core/src/main.js", name), ("core/package.json", dependencies ? "{}" : "{ }"), .. dependencies ? new[] { ("core/node_modules/a.js", "a") } : []]));
        var github = Github(new Routes
        {
            ["https://github.com/o/r/archive/v1.zip"] = Bytes(Backend("v1", true)),
            ["https://github.com/o/r/archive/v2.zip"] = Bytes(Backend("v2", false)),
            ["https://github.com/o/r/archive/v3.zip"] = Bytes(Backend("v3", true)),
        });
        var package = new BackendPackage(paths, github, new NodeRuntime(paths, github.Http, _ => { }), _ => { });
        BackendVersion Version(string tag) => new(tag, GitHubClient.SourceArchiveUrl("o/r", tag), tag);

        var running = await package.InstallAsync(Version("v1"), null, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidOperationException>(() => package.InstallAsync(Version("v2"), null, TestContext.Current.CancellationToken));
        await package.Cleaning;
        var left = Directory.GetFileSystemEntries(paths.BackendVersions).Select(Path.GetFileName).ToList();
        await package.InstallAsync(Version("v3"), null, TestContext.Current.CancellationToken);

        // The failed v2 used to count as the previous version, so v3 removed v1 under the running backend.
        Assert.True(File.Exists(Path.Combine(running.Folder, "src", "main.js")));
        Assert.Equal(["v1"], left);
        Assert.Equal("v3", package.Installed!.Id);
    }

    [Fact]
    public async Task TheRunningBackendsVersionOutlivesSeveralUpdates()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var runtime = Path.Combine(paths.Runtime, "node");
        Directory.CreateDirectory(runtime);
        File.WriteAllText(Path.Combine(runtime, "node.exe"), "node");
        File.WriteAllText(Path.Combine(paths.Runtime, "node.json"), """{"Version":"v24.22.0","Folder":"node"}""");
        var zip = File.ReadAllBytes(Zip(folder.Combine("backend.zip"), ("core/src/main.js", "main"), ("core/package.json", "{}"), ("core/node_modules/a.js", "a")));
        var routes = new Routes();
        string? inUse = null;
        var github = Github(routes);
        var package = new BackendPackage(paths, github, new NodeRuntime(paths, github.Http, _ => { }), _ => { }, () => inUse);
        async Task<InstalledBackend> Install(string tag)
        {
            routes[GitHubClient.SourceArchiveUrl("o/r", tag)] = Bytes(zip);
            var installed = await package.InstallAsync(new BackendVersion(tag, GitHubClient.SourceArchiveUrl("o/r", tag), tag), null, TestContext.Current.CancellationToken);
            await Task.Delay(20, TestContext.Current.CancellationToken); // the versions are ordered by when they were made
            return installed;
        }

        inUse = (await Install("v1")).Folder;
        await Install("v2");
        await Install("v3");
        await Install("v4");
        await package.Cleaning;
        Assert.Equal(["v1", "v3", "v4"], Directory.GetDirectories(paths.BackendVersions).Select(Path.GetFileName).Order());

        inUse = null;
        await Install("v5");
        await package.Cleaning;
        Assert.Equal(["v4", "v5"], Directory.GetDirectories(paths.BackendVersions).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task AnInstallThatFailsAtItsLastStepsLeavesTheWorkingVersionWhole()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var runtime = Path.Combine(paths.Runtime, "node");
        Directory.CreateDirectory(runtime);
        File.WriteAllText(Path.Combine(runtime, "node.exe"), "node");
        File.WriteAllText(Path.Combine(paths.Runtime, "node.json"), """{"Version":"v24.22.0","Folder":"node"}""");
        var zip = File.ReadAllBytes(Zip(folder.Combine("backend.zip"), ("core/src/main.js", "main"), ("core/package.json", "{}"), ("core/node_modules/a.js", "a")));
        var github = Github(new Routes
        {
            [GitHubClient.SourceArchiveUrl("o/r", "v1")] = Bytes(zip),
            [GitHubClient.SourceArchiveUrl("o/r", "v2")] = Bytes(zip),
        });
        var package = new BackendPackage(paths, github, new NodeRuntime(paths, github.Http, _ => { }), _ => { });
        Task<InstalledBackend> Install(string tag) => package.InstallAsync(new BackendVersion(tag, GitHubClient.SourceArchiveUrl("o/r", tag), tag), null, TestContext.Current.CancellationToken);
        var first = await Install("v1");

        // The marker can't be written, as on a full disk: v1 is still the installed one.
        var blocked = Path.Combine(paths.Backend, "installed.json.tmp");
        Directory.CreateDirectory(blocked);
        await Assert.ThrowsAnyAsync<Exception>(() => Install("v2"));
        Assert.Equal(first, package.Installed);
        Directory.Delete(blocked);

        // The release goes back to v1 while the backend still runs in it: it isn't touched, and v2 stays installed.
        var second = await Install("v2");
        using (File.OpenRead(Path.Combine(first.Folder, "package.json")))
        {
            await Assert.ThrowsAnyAsync<Exception>(() => Install("v1"));
        }

        Assert.True(File.Exists(Path.Combine(first.Folder, "src", "main.js")));
        Assert.True(File.Exists(Path.Combine(first.Folder, "node_modules", "a.js")));
        Assert.Equal(second, package.Installed);
    }

    [Fact]
    public async Task ATamperedNodeDownloadIsRefused()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var github = Github(new Routes
        {
            ["https://nodejs.org/dist/index.json"] = Json(NodeIndex),
            ["https://nodejs.org/dist/v24.22.0/SHASUMS256.txt"] = Text($"{new string('0', 64)}  node-v24.22.0-win-x64.zip\n"),
            ["https://nodejs.org/dist/v24.22.0/node-v24.22.0-win-x64.zip"] = Bytes(File.ReadAllBytes(Zip(folder.Combine("node.zip"), ("node-v24.22.0-win-x64/node.exe", "node")))),
        });
        var node = new NodeRuntime(paths, github.Http, _ => { });

        await Assert.ThrowsAsync<InvalidDataException>(() => node.EnsureAsync(null, TestContext.Current.CancellationToken));
        Assert.Null(node.Executable);
    }

    [Fact]
    public void IncompleteInstallMarkersMeanNotInstalled()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        Directory.CreateDirectory(paths.Runtime);
        Directory.CreateDirectory(paths.Backend);
        File.WriteAllText(Path.Combine(paths.Runtime, "node.json"), """{"Version":"v24.22.0","Executable":"C:/old/node.exe"}""");
        File.WriteAllText(Path.Combine(paths.Backend, "installed.json"), """{"Id":"main-abc"}""");

        Assert.Null(new NodeRuntime(paths, new HttpClient(), _ => { }).Executable);
        Assert.Null(new BackendPackage(paths, Github(new Routes()), null!, _ => { }).Installed);

        File.WriteAllText(Path.Combine(paths.Backend, "installed.json"), "not json");
        Assert.Null(new BackendPackage(paths, Github(new Routes()), null!, _ => { }).Installed);
    }

    /// <summary>The public path for real: Node.js from nodejs.org, Core-Backend from GitHub, npm ci, then the backend runs.</summary>
    [Fact]
    public async Task InstallsAndRunsTheRealManagedBackend()
    {
        if (Environment.GetEnvironmentVariable("CORE_LAUNCHER_NETWORK_TESTS") != "1")
        {
            Assert.Skip("Set CORE_LAUNCHER_NETWORK_TESTS=1 to download Node.js and Core-Backend for real");
        }

        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        using var http = GitHubClient.CreateHttpClient();
        var log = new LogChannel("Launcher");
        var node = new NodeRuntime(paths, http, log.Write);
        var package = new BackendPackage(paths, new GitHubClient(http), node, log.Write);

        var installed = await package.UpdateAsync("PongooDev/Core-Backend", null, TestContext.Current.CancellationToken);
        Assert.NotNull(installed);

        using var job = new JobObject();
        using var output = new LogChannel("Backend");
        var backend = new BackendHost(job, output, log);
        backend.Configure(new BackendTarget(true, node.Executable!, installed.Folder, paths.BackendData, 0));
        backend.Start();
        Assert.True(await backend.WaitReadyAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken), string.Join('\n', log.Snapshot().Concat(output.Snapshot())));
        await backend.StopAsync();
        TestContext.Current.SendDiagnosticMessage(string.Join('\n', log.Snapshot()));
    }

    /// <summary>The Core DLLs from CoreV2's latest release for real, each checked against GitHub's digest and loadable as x64.</summary>
    [Fact]
    public async Task DownloadsTheRealCoreDlls()
    {
        if (Environment.GetEnvironmentVariable("CORE_LAUNCHER_NETWORK_TESTS") != "1")
        {
            Assert.Skip("Set CORE_LAUNCHER_NETWORK_TESTS=1 to download the Core DLLs for real");
        }

        using var folder = new TempFolder();
        using var http = GitHubClient.CreateHttpClient();
        var log = new List<string>();
        var store = new Hosting.Dlls.DllStore(new LauncherPaths(folder.Combine("Launcher")), new GitHubClient(http), log.Add);
        store.Configure(new Hosting.Settings.DllSettings());

        await store.RefreshAsync(null, TestContext.Current.CancellationToken);

        Assert.NotNull(store.ReleaseTag);
        foreach (var role in Hosting.Dlls.CoreDlls.All)
        {
            Assert.Equal(Hosting.Dlls.CoreDlls.FileName(role), Path.GetFileName(store.Resolve(role)));
        }

        TestContext.Current.SendDiagnosticMessage(string.Join('\n', log));
    }

    private static string Release(string tag, params (string Name, string Content)[] assets) =>
        $$"""{"tag_name":"{{tag}}","published_at":"2026-10-20T10:00:00Z","assets":[{{string.Join(',', assets.Select(asset =>
            $$"""{"name":"{{asset.Name}}","size":{{Encoding.UTF8.GetByteCount(asset.Content)}},"digest":"sha256:{{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(asset.Content)))}}","browser_download_url":"https://example.test/{{asset.Name}}"}"""))}}]}""";

    private static string Zip(string path, params (string Name, string Content)[] entries)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(content);
        }

        return path;
    }

    private static GitHubClient Github(Routes routes) => new(new HttpClient(routes));

    private static Func<HttpResponseMessage> Json(string json) => () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static Func<HttpResponseMessage> Text(string text) => () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) };

    private static Func<HttpResponseMessage> Bytes(byte[] bytes) => () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private sealed class Routes : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = [];

        public Func<HttpResponseMessage> this[string url]
        {
            set => _routes[url] = value;
        }

        public void Remove(string url) => _routes.Remove(url);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_routes.TryGetValue(request.RequestUri!.ToString(), out var respond) ? respond() : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
