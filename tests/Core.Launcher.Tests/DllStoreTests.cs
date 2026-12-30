using System.Net;
using System.Text;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

public sealed class DllStoreTests
{
    private static readonly string System32 = Environment.SystemDirectory;

    private const string ReleaseJson = """
        {
          "tag_name": "v0.1.0",
          "published_at": "2026-10-20T10:00:00Z",
          "assets": [
            { "name": "Core.dll", "size": 4, "digest": "sha256:9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08", "browser_download_url": "https://example.test/Core.dll" },
            { "name": "CoreClient.dll", "size": 10, "digest": null, "browser_download_url": "https://example.test/CoreClient.dll" },
            { "name": "Source.zip", "size": 99, "browser_download_url": "https://example.test/Source.zip" }
          ]
        }
        """;

    private static DllStore Store(TempFolder folder, HttpMessageHandler? handler = null, List<string>? log = null) =>
        new(new LauncherPaths(folder.Combine("Launcher")), new GitHubClient(new HttpClient(handler ?? new Respond(HttpStatusCode.NotFound))), (log ?? []).Add);

    [Fact]
    public void LocalDllsAreCopiedWithTheirPdbUnderTheirHash()
    {
        using var folder = new TempFolder();
        var build = folder.Combine("x64", "Release");
        Directory.CreateDirectory(build);
        File.Copy(Path.Combine(System32, "version.dll"), Path.Combine(build, "Core.dll"));
        File.WriteAllText(Path.Combine(build, "Core.pdb"), "symbols");

        var store = Store(folder);
        store.Configure(new DllSettings { Source = DllSource.Local, LocalFolder = build });
        var first = store.Resolve(DllRole.Server);

        Assert.StartsWith(folder.Combine("Launcher", "Dlls", "Local"), first);
        Assert.Equal("Core.dll", Path.GetFileName(first));
        Assert.Equal(File.ReadAllBytes(Path.Combine(build, "Core.dll")), File.ReadAllBytes(first));
        Assert.Equal("symbols", File.ReadAllText(Path.Combine(Path.GetDirectoryName(first)!, "Core.pdb")));
        Assert.Equal(first, store.Resolve(DllRole.Server));

        File.Copy(Path.Combine(System32, "winmm.dll"), Path.Combine(build, "Core.dll"), true);
        var rebuilt = store.Resolve(DllRole.Server);
        Assert.NotEqual(first, rebuilt);
        Assert.True(File.Exists(first));
    }

    [Fact]
    public void MissingLocalDllsExplainThemselves()
    {
        using var folder = new TempFolder();
        var store = Store(folder);
        store.Configure(new DllSettings { Source = DllSource.Local, LocalFolder = "" });
        Assert.Contains("No local DLL folder", Assert.Throws<DllException>(() => store.Resolve(DllRole.Server)).Message);

        store.Configure(new DllSettings { Source = DllSource.Local, LocalFolder = folder.Path });
        Assert.Contains("CoreClient.dll doesn't exist", Assert.Throws<DllException>(() => store.Resolve(DllRole.Client)).Message);

        File.WriteAllText(folder.Combine("Core.dll"), "not a DLL");
        Assert.Contains("isn't a Windows image", Assert.Throws<DllException>(() => store.Resolve(DllRole.Server)).Message);
    }

    [Fact]
    public async Task NoReleaseYetIsReportedAndResolveExplains()
    {
        using var folder = new TempFolder();
        var log = new List<string>();
        var store = Store(folder, new Respond(HttpStatusCode.NotFound), log);
        store.Configure(new DllSettings());

        await store.RefreshAsync(null, TestContext.Current.CancellationToken);

        Assert.Contains("PongooDev/CoreV2 has no release yet", log);
        Assert.Null(store.ReleaseTag);
        Assert.Contains("No PongooDev/CoreV2 release is downloaded", Assert.Throws<DllException>(() => store.Resolve(DllRole.Server)).Message);
    }

    [Fact]
    public async Task OfflineWithoutADownloadedReleaseSaysSo()
    {
        using var folder = new TempFolder();
        var store = Store(folder, new Offline());
        store.Configure(new DllSettings());

        await store.RefreshAsync(null, TestContext.Current.CancellationToken);

        Assert.Contains("Check this PC's internet", store.Problem);
        Assert.Contains("Check this PC's internet", Assert.Throws<DllException>(() => store.Resolve(DllRole.Server)).Message);
    }

    private sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known.");
    }

    [Fact]
    public async Task OfflineFallsBackToTheNewestDownloadedRelease()
    {
        using var folder = new TempFolder();
        foreach (var (tag, published) in new[] { ("v1", "2026-10-01T00:00:00Z"), ("v2", "2026-10-10T00:00:00Z") })
        {
            var release = folder.Combine("Launcher", "Dlls", "Release", tag);
            Directory.CreateDirectory(release);
            File.Copy(Path.Combine(System32, "version.dll"), Path.Combine(release, "Core.dll"));
            File.WriteAllText(Path.Combine(release, "release.json"), $$"""{"Tag":"{{tag}}","PublishedAt":"{{published}}","Assets":["Core.dll"]}""");
        }

        var store = Store(folder, new Respond(HttpStatusCode.ServiceUnavailable));
        store.Configure(new DllSettings());
        await store.RefreshAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal("v2", store.ReleaseTag);
        Assert.Equal(folder.Combine("Launcher", "Dlls", "Release", "v2", "Core.dll"), store.Resolve(DllRole.Server));
    }

    [Fact]
    public async Task ADllAnAntivirusRemovedIsDownloadedAgain()
    {
        using var folder = new TempFolder();
        var release = folder.Combine("Launcher", "Dlls", "Release", "v0.1.0");
        Directory.CreateDirectory(release);
        File.WriteAllText(Path.Combine(release, "CoreClient.dll"), "in use");
        File.WriteAllText(Path.Combine(release, "release.json"), """{"Tag":"v0.1.0","PublishedAt":"2026-10-20T10:00:00Z","Assets":["Core.dll","CoreClient.dll"]}""");
        var log = new List<string>();
        var store = Store(folder, new Files(new() { ["/releases/latest"] = ReleaseJson, ["/Core.dll"] = "test" }), log);
        store.Configure(new DllSettings());

        // A running client has CoreClient.dll loaded, so only the one that is gone may be written.
        using (File.Open(Path.Combine(release, "CoreClient.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await store.RefreshAsync(null, TestContext.Current.CancellationToken);
        }

        Assert.Equal("test", File.ReadAllText(Path.Combine(release, "Core.dll")));
        Assert.Equal("in use", File.ReadAllText(Path.Combine(release, "CoreClient.dll")));
        Assert.Equal("v0.1.0", store.ReleaseTag);
        Assert.Contains(log, line => line.StartsWith("Core.dll of release v0.1.0 is gone", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4096)]
    public async Task ADllAPowerCutLeftEmptyIsDownloadedAgain(int zeroes)
    {
        using var folder = new TempFolder();
        var release = folder.Combine("Launcher", "Dlls", "Release", "v0.1.0");
        Directory.CreateDirectory(release);
        File.WriteAllBytes(Path.Combine(release, "Core.dll"), new byte[zeroes]);
        File.WriteAllText(Path.Combine(release, "CoreClient.dll"), "client");
        File.WriteAllText(Path.Combine(release, "release.json"), """{"Tag":"v0.1.0","PublishedAt":"2026-10-20T10:00:00Z","Assets":["Core.dll","CoreClient.dll"]}""");
        var store = Store(folder, new Files(new() { ["/releases/latest"] = ReleaseJson, ["/Core.dll"] = "test" }));
        store.Configure(new DllSettings());

        await store.RefreshAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal("test", File.ReadAllText(Path.Combine(release, "Core.dll")));
        Assert.Equal("client", File.ReadAllText(Path.Combine(release, "CoreClient.dll")));
    }

    [Theory]
    [InlineData("""{"Tag":"v0.1.0","PublishedAt":"2026-10-20T10:00:00Z","Assets":["Core.dll","CoreClient.dll"]}""")]
    [InlineData("")]
    public async Task ADllTheHostPutInAReleasesPlaceIsKept(string marker)
    {
        using var folder = new TempFolder();
        var release = folder.Combine("Launcher", "Dlls", "Release", "v0.1.0");
        Directory.CreateDirectory(release);
        File.WriteAllText(Path.Combine(release, "Core.dll"), "the host's own build");
        File.WriteAllText(Path.Combine(release, "CoreClient.dll"), "client");
        File.WriteAllText(Path.Combine(release, "release.json"), marker);
        var store = Store(folder, new Files(new() { ["/releases/latest"] = ReleaseJson, ["/Core.dll"] = "test", ["/CoreClient.dll"] = "0123456789" }));
        store.Configure(new DllSettings());

        await store.RefreshAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal("the host's own build", File.ReadAllText(Path.Combine(release, "Core.dll")));
        Assert.Equal("v0.1.0", store.ReleaseTag);
    }

    [Fact]
    public async Task WithALocalFolderNothingIsDownloadedEvenWhenItsDllIsMissing()
    {
        using var folder = new TempFolder();
        var local = folder.Combine("local");
        Directory.CreateDirectory(local);
        var store = Store(folder, new Files(new() { ["/releases/latest"] = ReleaseJson, ["/Core.dll"] = "test", ["/CoreClient.dll"] = "0123456789" }));
        store.Configure(new DllSettings { Source = DllSource.Local, LocalFolder = local });

        await store.RefreshAsync(null, TestContext.Current.CancellationToken);

        Assert.Empty(Directory.GetFiles(local));
        Assert.Null(store.ReleaseTag);
        Assert.False(Directory.Exists(folder.Combine("Launcher", "Dlls", "Release")));
    }

    [Fact]
    public async Task ARemovedDllThatCannotBeDownloadedNamesTheFolderToAllow()
    {
        using var folder = new TempFolder();
        var release = folder.Combine("Launcher", "Dlls", "Release", "v1");
        Directory.CreateDirectory(release);
        File.WriteAllText(Path.Combine(release, "release.json"), """{"Tag":"v1","PublishedAt":"2026-10-20T10:00:00Z","Assets":["Core.dll"]}""");
        var store = Store(folder, new Respond(HttpStatusCode.ServiceUnavailable));
        store.Configure(new DllSettings());
        await store.RefreshAsync(null, TestContext.Current.CancellationToken);

        var message = Assert.Throws<DllException>(() => store.Resolve(DllRole.Server)).Message;
        Assert.Contains($"Core.dll is gone from {release}", message);
        Assert.Contains("Release v1 has no CoreClient.dll", Assert.Throws<DllException>(() => store.Resolve(DllRole.Client)).Message);
    }

    [Fact]
    public async Task ADownloadThatGoesDeadFails()
    {
        using var folder = new TempFolder();
        using var http = new HttpClient(new Dead());

        await Assert.ThrowsAsync<DownloadStalledException>(() => Downloads.FileAsync(http, "https://example.test/Core.dll", folder.Combine("Core.dll"),
            100, null, null, TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(200)).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task TheDllsOfAReleaseAreDownloadedSideBySide()
    {
        using var folder = new TempFolder();
        var together = new Together(2);
        var store = new DllStore(new LauncherPaths(folder.Combine("Launcher")), new GitHubClient(new HttpClient(together)), _ => { });
        Assert.False(store.HasDownloaded);

        await store.RefreshAsync(null, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Null(store.Problem);
        Assert.Equal("v0.1.0", store.ReleaseTag);
        Assert.True(store.HasDownloaded);
    }

    /// <summary>Lists the release, and answers its files only once <paramref name="count"/> were asked for.</summary>
    private sealed class Together(int count) : HttpMessageHandler
    {
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _asked;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host == "api.github.com")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ReleaseJson) };
            }

            if (Interlocked.Increment(ref _asked) == count)
            {
                _all.SetResult();
            }

            await _all.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.RequestUri.AbsolutePath == "/Core.dll" ? "test" : "0123456789") };
        }
    }

    [Fact]
    public void ReleaseJsonParses()
    {
        var release = GitHubClient.ParseRelease(ReleaseJson);

        Assert.Equal("v0.1.0", release.Tag);
        Assert.Equal(new DateTimeOffset(2026, 10, 20, 10, 0, 0, TimeSpan.Zero), release.PublishedAt);
        Assert.Equal(["Core.dll", "CoreClient.dll", "Source.zip"], release.Assets.Select(asset => asset.Name));
        Assert.Equal("9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08", release.Assets[0].Sha256);
        Assert.Null(release.Assets[1].Sha256);
    }

    [Fact]
    public async Task DownloadsAreCheckedAgainstTheReleaseDigest()
    {
        using var folder = new TempFolder();
        var asset = GitHubClient.ParseRelease(ReleaseJson).Assets[0];

        var good = new GitHubClient(new HttpClient(new Respond(HttpStatusCode.OK, "test")));
        await good.DownloadAssetAsync(asset, folder.Combine("Core.dll"), null, TestContext.Current.CancellationToken);
        Assert.Equal("test", File.ReadAllText(folder.Combine("Core.dll")));

        var tampered = new GitHubClient(new HttpClient(new Respond(HttpStatusCode.OK, "TEST")));
        await Assert.ThrowsAsync<InvalidDataException>(() => tampered.DownloadAssetAsync(asset, folder.Combine("Other.dll"), null, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(folder.Combine("Other.dll")));

        var truncated = new GitHubClient(new HttpClient(new Respond(HttpStatusCode.OK, "tes")));
        await Assert.ThrowsAsync<InvalidDataException>(() => truncated.DownloadAssetAsync(asset, folder.Combine("Short.dll"), null, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(folder.Combine("Short.dll.download")));
    }

    /// <summary>Answers a URL by its path's end; 404 for any other.</summary>
    private sealed class Files(Dictionary<string, string> bodies) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(bodies.FirstOrDefault(body => request.RequestUri!.AbsolutePath.EndsWith(body.Key, StringComparison.Ordinal)) is { Key: not null } found
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(found.Value)) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    /// <summary>Sends the headers and a few bytes, then nothing more.</summary>
    private sealed class Dead : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var pipe = new System.IO.Pipelines.Pipe();
            pipe.Writer.WriteAsync(new byte[10], cancellationToken).AsTask().Wait(cancellationToken);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(pipe.Reader.AsStream()) });
        }
    }

    private sealed class Respond(HttpStatusCode status, string body = "") : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) });
    }
}
