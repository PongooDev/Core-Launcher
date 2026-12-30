using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Components;

namespace Core.Launcher.Tests;

/// <summary>A Core-Backend update that takes what didn't change from the installed version, against a GitHub in memory.</summary>
public sealed class BackendUpdateTests
{
    private static readonly (string Path, string Content)[] First =
    [
        ("src/main.js", "main 1"), ("src/party.js", "party"), ("src/old name.js", "renamed"), ("src/gone/only.js", "gone"),
        ("gamedata/items.json", "[1,2,3]"), ("package.json", "{}"), ("package-lock.json", "lock 1"),
    ];

    private static readonly (string Path, string Content)[] Second =
    [
        ("src/main.js", "main 2"), ("src/party.js", "party"), ("src/new #1.js", "renamed"), ("src/added.js", ""),
        ("gamedata/items.json", "[1,2,3]"), ("package.json", "{}"), ("package-lock.json", "lock 1"),
    ];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OnlyTheChangedFilesAreDownloadedAndDeletedOnesAreGone()
    {
        using var test = new Installed();
        await test.InstallAsync("v1", First);
        await test.UpdateAsync("v2", Second);

        test.IsExactly("v2", Second);
        Assert.False(Directory.Exists(test.PathOf("v2", "src/gone")));
        Assert.Equal(["added.js", "main.js", "new #1.js"], test.GitHub.Files);
        Assert.DoesNotContain(test.GitHub.Requests, url => url.EndsWith("v2.zip"));
        Assert.Equal(1, test.NpmRuns);
        Assert.True(File.Exists(test.PathOf("v2", "node_modules/made.txt")));
        Assert.Contains("Updating Core-Backend: 3 changed files", test.Progress);

        // The version before it is still whole, with its own package files.
        test.IsExactly("v1", First);
        File.AppendAllText(test.PathOf("v2", "package.json"), " ");
        Assert.Equal("{}", File.ReadAllText(test.PathOf("v1", "package.json")));
    }

    [Fact]
    public async Task RemovingAnOldVersionLeavesTheFilesItSharesWithTheNewOne()
    {
        using var test = new Installed();
        await test.InstallAsync("v1", First);
        await test.UpdateAsync("v2", Second);
        await test.UpdateAsync("v3", First);
        await test.UpdateAsync("v4", Second);

        Assert.Equal(["v3", "v4"], Directory.GetDirectories(test.Paths.BackendVersions).Select(Path.GetFileName).Order());
        test.IsExactly("v3", First);
        test.IsExactly("v4", Second);
        Assert.Equal(1, test.NpmRuns);
    }

    [Theory]
    [InlineData("package.json", "{ }")]
    [InlineData("package-lock.json", "lock 2")]
    public async Task ChangedPackageFilesInstallTheDependenciesAgain(string name, string content)
    {
        using var test = new Installed();
        await test.InstallAsync("v1", First);
        (string, string)[] changed = [.. First.Where(file => file.Path != name), (name, content)];
        await test.UpdateAsync("v2", changed);

        test.IsExactly("v2", changed);
        Assert.Equal(2, test.NpmRuns);
        Assert.Equal([name], test.GitHub.Files);
    }

    [Fact]
    public async Task AnotherNodeOrADamagedDependencyInstallsTheDependenciesAgain()
    {
        using var test = new Installed();
        await test.InstallAsync("v1", First);
        test.UseNode("v24.23.0");
        await test.UpdateAsync("v2", Second);
        Assert.Equal(2, test.NpmRuns);

        File.WriteAllText(test.PathOf("v2", "node_modules/made.txt"), "damaged");
        await test.UpdateAsync("v3", First);
        Assert.Equal(3, test.NpmRuns);
        Assert.NotEqual("damaged", File.ReadAllText(test.PathOf("v3", "node_modules/made.txt")));
    }

    /// <summary>Damaged after an update too, when sizes and times are trusted, and through the older version's link to the file.</summary>
    [Fact]
    public async Task DamagedAndMissingInstalledFilesAreDownloadedAgain()
    {
        using var test = new Installed();
        await test.InstallAsync("v1", First);
        File.WriteAllText(test.PathOf("v1", "gamedata/items.json"), "[1,2,4]");
        await test.UpdateAsync("v2", Second);
        test.IsExactly("v2", Second);
        Assert.Contains("items.json", test.GitHub.Files);

        File.Delete(test.PathOf("v2", "gamedata/items.json"));
        File.WriteAllText(test.PathOf("v1", "src/party.js"), "patry");
        await test.UpdateAsync("v3", Second);
        test.IsExactly("v3", Second);
        Assert.Equal(["items.json", "party.js"], test.GitHub.Files);
    }

    [Fact]
    public async Task AnInstallOfAnOlderLauncherIsReadInsteadOfTrusted()
    {
        using var test = new Installed();
        await test.InstallAsync("v1", First);
        File.Delete(test.FileList);
        await test.UpdateAsync("v2", Second);

        test.IsExactly("v2", Second);
        Assert.Equal(3, test.GitHub.Files.Count);
        Assert.Equal(2, test.NpmRuns);
    }

    [Fact]
    public async Task RepairDownloadsEverything()
    {
        using var test = new Installed();
        await test.InstallAsync("v1", First);
        await test.UpdateAsync("v2", Second, repair: true);

        test.IsExactly("v2", Second);
        Assert.Empty(test.GitHub.Files);
        Assert.Equal(2, test.NpmRuns);
    }

    [Theory]
    [InlineData("truncated")]
    [InlineData("rate limit")]
    [InlineData("wrong content")]
    [InlineData("missing file")]
    [InlineData("symlink")]
    [InlineData("outside")]
    [InlineData("not json")]
    [InlineData("too many")]
    [InlineData("too large")]
    public async Task AnythingUnexpectedDownloadsAllOfIt(string problem)
    {
        using var test = new Installed();
        await test.InstallAsync("v1", First);
        test.GitHub.Problem = problem;
        await test.UpdateAsync("v2", Second);

        test.IsExactly("v2", Second);
        Assert.Contains(test.GitHub.Requests, url => url.EndsWith("v2.zip"));
        Assert.Single(test.Log, line => line.StartsWith("Can't update Core-Backend v1 to v2"));
        Assert.Equal(1, test.NpmRuns);
    }

    [Fact]
    public async Task ACancelledUpdateLeavesTheInstalledVersion()
    {
        using var test = new Installed();
        await test.InstallAsync("v1", First);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        test.GitHub.OnFile = cancel.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test.UpdateAsync("v2", Second, cancellation: cancel.Token));

        Assert.Equal("v1", test.Package.Installed!.Id);
        test.IsExactly("v1", First);
        Assert.Equal(["v1"], Directory.GetFileSystemEntries(test.Paths.BackendVersions).Select(Path.GetFileName));
        Assert.DoesNotContain(test.GitHub.Requests, url => url.EndsWith("v2.zip"));

        test.GitHub.OnFile = null;
        await test.UpdateAsync("v2", Second);
        test.IsExactly("v2", Second);
    }

    private sealed class Installed : IDisposable
    {
        private readonly TempFolder _folder = new();

        public Installed()
        {
            Paths = new LauncherPaths(_folder.Combine("Launcher"));
            UseNode("v24.22.0");
            var client = new GitHubClient(new HttpClient(GitHub));
            Package = new BackendPackage(Paths, client, new NodeRuntime(Paths, client.Http, _ => { }), Log.Add)
            {
                DependencyInstaller = (_, folder, _) =>
                {
                    Directory.CreateDirectory(Path.Combine(folder, "node_modules", "express"));
                    File.WriteAllText(Path.Combine(folder, "node_modules", "made.txt"), $"run {++NpmRuns}");
                    File.WriteAllText(Path.Combine(folder, "node_modules", "express", "index.js"), "express");
                    return Task.CompletedTask;
                },
            };
        }

        public LauncherPaths Paths { get; }

        public FakeGitHub GitHub { get; } = new();

        public BackendPackage Package { get; }

        public List<string> Log { get; } = [];

        public List<string> Progress { get; } = [];

        public string FileList => Path.Combine(Paths.Backend, "installed-files.json");

        public int NpmRuns { get; private set; }

        public string PathOf(string version, string path) => Path.Combine(Paths.BackendVersions, version, path);

        public void UseNode(string version)
        {
            var folder = Path.Combine(Paths.Runtime, version);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "node.exe"), "");
            File.WriteAllText(Path.Combine(Paths.Runtime, "node.json"), JsonSerializer.Serialize(new { Version = version, Folder = version }));
        }

        public Task InstallAsync(string tag, (string, string)[] files) => UpdateAsync(tag, files);

        public async Task UpdateAsync(string tag, (string Path, string Content)[] files, bool repair = false, CancellationToken? cancellation = null)
        {
            GitHub.Release(tag, files);
            Progress.Clear();
            await Package.UpdateAsync("o/r", new Reports(Progress), cancellation ?? Cancellation, repair);
            await Package.Cleaning;
            await Task.Delay(20, Cancellation); // the versions are ordered by when they were made
        }

        public void IsExactly(string version, (string Path, string Content)[] files)
        {
            var root = Path.Combine(Paths.BackendVersions, version);
            var found = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Select(file => (Path: Path.GetRelativePath(root, file).Replace('\\', '/'), Content: File.ReadAllText(file)))
                .Where(file => !file.Path.StartsWith("node_modules/"));
            Assert.Equal(files.OrderBy(file => file.Path, StringComparer.Ordinal), found.OrderBy(file => file.Path, StringComparer.Ordinal));
        }

        public void Dispose() => _folder.Dispose();
    }

    private sealed class Reports(List<string> lines) : IProgress<string>
    {
        public void Report(string value) => lines.Add(value);
    }

    /// <summary>One repository, "o/r": its latest release, that release's archive, list of files and files.</summary>
    private sealed class FakeGitHub : HttpMessageHandler
    {
        private string _tag = "";
        private (string Path, string Content)[] _files = [];

        public string? Problem { get; set; }

        public Action? OnFile { get; set; }

        public ConcurrentQueue<string> Requests { get; } = [];

        /// <summary>The names of the files downloaded one by one.</summary>
        public List<string> Files => [.. Requests.Where(url => url.StartsWith("https://raw.")).Select(url => Uri.UnescapeDataString(url[(url.LastIndexOf('/') + 1)..])).Order(StringComparer.Ordinal)];

        public void Release(string tag, (string, string)[] files)
        {
            (_tag, _files) = (tag, files);
            Requests.Clear();
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Enqueue(url);
            var raw = $"https://raw.githubusercontent.com/o/r/{_tag}/";
            if (url == "https://api.github.com/repos/o/r/releases/latest")
            {
                return Answer(Encoding.UTF8.GetBytes($$"""{"tag_name":"{{_tag}}"}"""));
            }

            if (url == $"https://github.com/o/r/archive/{_tag}.zip")
            {
                return Answer(Archive());
            }

            if (url == $"https://api.github.com/repos/o/r/git/trees/{_tag}?recursive=1")
            {
                return Problem switch
                {
                    "rate limit" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)),
                    "not json" => Answer(Encoding.UTF8.GetBytes("<html>")),
                    _ => Answer(Encoding.UTF8.GetBytes(Tree()), compressed: true),
                };
            }

            if (url.StartsWith(raw) && _files.FirstOrDefault(file => file.Path == Uri.UnescapeDataString(url[raw.Length..])) is { Path: not null } found && Problem != "missing file")
            {
                OnFile?.Invoke();
                cancellationToken.ThrowIfCancellationRequested();
                return Answer(Encoding.UTF8.GetBytes(Problem == "wrong content" ? found.Content.ToUpperInvariant() : found.Content), compressed: true);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private string Tree()
        {
            var entries = _files.Select(file => Entry(file.Path, "100644", GitHubClient.BlobSha(new MemoryStream(Encoding.UTF8.GetBytes(file.Content))), Encoding.UTF8.GetByteCount(file.Content))).ToList();
            entries.Add(new { path = "src", mode = "040000", type = "tree", sha = new string('1', 40) });
            entries.AddRange(Problem switch
            {
                "symlink" => [Entry("link", "120000", new string('2', 40), 4)],
                "outside" => [Entry("../../outside.js", "100644", new string('2', 40), 4)],
                "too many" => Enumerable.Range(0, 1000).Select(index => Entry($"many/{index}", "100644", new string('2', 40), 4)),
                "too large" => [Entry("large", "100644", new string('2', 40), 1L << 30)],
                _ => [],
            });
            return JsonSerializer.Serialize(new { sha = new string('0', 40), tree = entries, truncated = Problem == "truncated" });
        }

        private static object Entry(string path, string mode, string sha, long size) => new { path, mode, type = "blob", sha, size };

        private byte[] Archive()
        {
            using var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                archive.CreateEntry("r-1/");
                foreach (var (path, content) in _files)
                {
                    using var writer = new StreamWriter(archive.CreateEntry("r-1/" + path).Open());
                    writer.Write(content);
                }
            }

            return stream.ToArray();
        }

        private static Task<HttpResponseMessage> Answer(byte[] bytes, bool compressed = false)
        {
            if (compressed)
            {
                using var stream = new MemoryStream();
                using (var gzip = new GZipStream(stream, CompressionLevel.Fastest))
                {
                    gzip.Write(bytes);
                }

                bytes = stream.ToArray();
            }

            var content = new ByteArrayContent(bytes);
            if (compressed)
            {
                content.Headers.ContentEncoding.Add("gzip");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
