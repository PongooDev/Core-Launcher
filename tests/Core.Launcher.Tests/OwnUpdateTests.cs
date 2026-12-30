using System.ComponentModel;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Components;

namespace Core.Launcher.Tests;

public sealed class OwnUpdateTests : IDisposable
{
    private const string Latest = "https://api.github.com/repos/PongooDev/Core-Launcher/releases/latest";
    private const string Exe = "https://example.test/CoreLauncher.exe";

    private readonly TempFolder _folder = new();
    private readonly Clock _clock = new();
    private readonly GitHub _github = new();
    private readonly List<string> _log = [];
    private readonly List<string> _restarts = [];
    private readonly string _executable;
    private bool _inUse;
    private bool _occupied;

    public OwnUpdateTests()
    {
        _executable = _folder.Combine("CoreLauncher.exe");
        File.WriteAllText(_executable, "old");
    }

    public void Dispose() => _folder.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private OwnUpdate Create(string? updatedTo = null, string? executable = "") => new(
        new LauncherUpdater(new GitHubClient(new HttpClient(_github, disposeHandler: false)), new Version(2, 0, 0), executable is "" ? _executable : executable, _log.Add), _clock, _log.Add)
    {
        InUse = () => _inUse,
        Occupied = () => _occupied,
        UpdatedTo = updatedTo,
        Restart = (path, tag) =>
        {
            _restarts.Add($"{Path.GetFileName(path)} {tag}: {File.ReadAllText(path)}");
            return Task.CompletedTask;
        },
    };

    private void Released(string tag) => _github.Tag = tag;

    /// <summary>Ticks as an open launcher does until <paramref name="done"/>; the clock goes a second each time.</summary>
    private async Task TickUntilAsync(OwnUpdate update, Func<bool> done)
    {
        for (var tick = 0; tick < 600 && !done(); ++tick)
        {
            _clock.Now += TimeSpan.FromSeconds(1);
            update.Tick(Token);
            await Task.Delay(5, Token);
        }

        Assert.True(done(), $"{update.Stage}: {update.Problem}\n{string.Join('\n', _log)}");
    }

    private async Task TickAsync(OwnUpdate update, int seconds)
    {
        for (var tick = 0; tick < seconds; ++tick)
        {
            _clock.Now += TimeSpan.FromSeconds(1);
            update.Tick(Token);
            await Task.Delay(1, Token);
        }
    }

    [Fact]
    public async Task ANewerReleaseGoesInAtTheStartWithoutAsking()
    {
        Released("v2.0.1");
        var update = Create();
        var said = new List<string>();
        update.Changed += () => said.Add(update.Text);

        Assert.True(await update.AtStartAsync(Token));

        Assert.Equal(["CoreLauncher.exe v2.0.1: new"], _restarts);
        Assert.Contains("Updating Core to 2.0.1…", said);
        Assert.Equal(OwnUpdateStage.Restarting, update.Stage);
        await TickAsync(update, 30);
        Assert.Single(_restarts);
    }

    [Theory]
    [InlineData("v2.0.0")]
    [InlineData("v1.9.18")]
    public async Task NothingHappensWithoutANewerRelease(string tag)
    {
        Released(tag);
        var update = Create();
        Assert.False(await update.AtStartAsync(Token));
        await TickAsync(update, 30);
        Assert.Empty(_restarts);
        Assert.Equal(("", OwnUpdateStage.None), (update.Text, update.Stage));
    }

    [Fact]
    public async Task TheRestartedLauncherDoesNotInstallTheSameReleaseAgainButDoesTheNextOne()
    {
        // The release's exe says 2.0.0: without this it would restart forever.
        Released("v2.0.1");
        var update = Create(updatedTo: "v2.0.1");
        Assert.False(await update.AtStartAsync(Token));
        await TickAsync(update, 60);
        Assert.Empty(_restarts);
        Assert.Equal(0, _github.Downloads);

        Released("v2.0.2");
        _clock.Now += OwnUpdate.CheckEvery;
        await TickUntilAsync(update, () => _restarts.Count > 0);
        Assert.StartsWith("CoreLauncher.exe v2.0.2", _restarts[0]);
    }

    [Fact]
    public async Task ARunningGameIsNeverInterruptedAndTheUpdateGoesInAfterIt()
    {
        var update = Create();
        Assert.False(await update.AtStartAsync(Token));
        Released("v2.0.1");
        _inUse = true;
        _clock.Now += OwnUpdate.CheckEvery;
        await TickAsync(update, 100);
        Assert.Equal((0, 0), (_restarts.Count, _github.Downloads));

        _inUse = false;
        await TickUntilAsync(update, () => _restarts.Count > 0);
        Assert.Equal(["CoreLauncher.exe v2.0.1: new"], _restarts);
    }

    [Fact]
    public async Task AGameStartedAfterTheDownloadStopsTheRestart()
    {
        Released("v2.0.1");
        var update = Create();
        _github.OnDownload = () => _inUse = true; // Play was pressed meanwhile
        Assert.False(await update.AtStartAsync(Token));
        Assert.Equal(OwnUpdateStage.Waiting, update.Stage);
        Assert.Contains("waits: a match runs", update.Text);
        await TickAsync(update, 100);
        Assert.Empty(_restarts);
        Assert.Equal("old", File.ReadAllText(_executable));

        _inUse = false;
        await TickAsync(update, 5);
        Assert.Empty(_restarts); // the player may start the game again right away
        await TickUntilAsync(update, () => _restarts.Count > 0);
        Assert.Equal(1, _github.Downloads);
    }

    [Fact]
    public async Task PlayAndASlowLineDoNotWaitForTheDownload()
    {
        Released("v2.0.1");
        _github.Hangs = true;
        var pressed = Create();
        var start = pressed.AtStartAsync(Token);
        await _github.Asked.Task.WaitAsync(TimeSpan.FromSeconds(20), Token);
        pressed.GiveWay();
        Assert.False(await start.WaitAsync(TimeSpan.FromSeconds(20), Token));
        Assert.Equal(OwnUpdateStage.Waiting, pressed.Stage);

        var slow = Create();
        slow.StartLimit = TimeSpan.FromMilliseconds(50);
        Assert.False(await slow.AtStartAsync(Token).WaitAsync(TimeSpan.FromSeconds(20), Token));
        Assert.Equal(OwnUpdateStage.Waiting, slow.Stage);
        _github.Hangs = false;
        await TickUntilAsync(slow, () => _restarts.Count > 0);
    }

    [Fact]
    public async Task UnsavedSettingsAndOpenQuestionsWaitToo()
    {
        Released("v2.0.1");
        _occupied = true;
        var update = Create();
        Assert.False(await update.AtStartAsync(Token));
        await TickAsync(update, 60);
        Assert.Empty(_restarts);
        _occupied = false;
        await TickUntilAsync(update, () => _restarts.Count > 0);
    }

    [Theory]
    [InlineData("offline")]
    [InlineData("limit")]
    [InlineData("download")]
    [InlineData("damaged")]
    [InlineData("folder")]
    [InlineData("antivirus")]
    public async Task AFailureLetsThisVersionGoOnAndTheNextStartTriesAgain(string what)
    {
        Released("v2.0.1");
        var update = Create();
        FileStream? held = null;
        switch (what)
        {
            case "offline":
                _github.Offline = true;
                break;
            case "limit":
                _github.Status = HttpStatusCode.Forbidden;
                break;
            case "download":
                _github.ExeStatus = HttpStatusCode.NotFound;
                break;
            case "damaged":
                _github.Sent = "bad";
                break;
            case "folder":
                // The exe can't be renamed, as in a folder that Windows doesn't let it write to.
                held = new FileStream(_executable, FileMode.Open, FileAccess.Read, FileShare.Read);
                break;
            case "antivirus":
                update.Restart = (_, _) => throw new Win32Exception(225);
                break;
        }

        Assert.False(await update.AtStartAsync(Token));
        await TickAsync(update, 60);

        Assert.Empty(_restarts);
        held?.Dispose();
        Assert.Equal("old", File.ReadAllText(_executable));
        if (what is "offline" or "limit")
        {
            Assert.Contains(_log, line => line.StartsWith("Couldn't check for a launcher update", StringComparison.Ordinal));
        }
        else
        {
            Assert.Equal(OwnUpdateStage.Failed, update.Stage);
            Assert.NotEmpty(update.Problem!);
            Assert.EndsWith("The next start tries again.", update.Text);
        }

        (_github.Offline, _github.Status, _github.ExeStatus, _github.Sent) = (false, HttpStatusCode.OK, HttpStatusCode.OK, "new");
        Assert.True(await Create().AtStartAsync(Token));
        Assert.Equal(["CoreLauncher.exe v2.0.1: new"], _restarts);
    }

    [Fact]
    public async Task AfterAFailureThePlayerMayTryAgainButNotDuringAGame()
    {
        Released("v2.0.1");
        _github.ExeStatus = HttpStatusCode.NotFound;
        var update = Create();
        await update.AtStartAsync(Token);
        _github.ExeStatus = HttpStatusCode.OK;

        _inUse = true;
        Assert.False(await update.NowAsync(Token));
        Assert.Empty(_restarts);
        _inUse = false;
        Assert.True(await update.NowAsync(Token));
        Assert.Single(_restarts);
    }

    [Fact]
    public async Task ThePlayerMayUpdateWhileSomethingRunsAndIsToldWhatItWaitsFor()
    {
        Released("v2.0.1");
        _inUse = true;
        var update = Create();
        Assert.False(await update.AtStartAsync(Token));
        Assert.Equal((OwnUpdateStage.Waiting, "Core 2.0.1 waits: a match runs"), (update.Stage, update.ShortText));

        Assert.False(await update.NowAsync(Token));
        Assert.Empty(_restarts);
        Assert.True(await update.NowAsync(Token, evenInUse: true));
        Assert.Single(_restarts);
    }

    [Fact]
    public async Task TheNewExeGoesInOnlyAfterPeopleHaveReadThatTheLauncherCloses()
    {
        Released("v2.0.1");
        var update = Create();
        var read = new TaskCompletionSource();
        var shown = new TaskCompletionSource();
        update.Shown = () =>
        {
            shown.SetResult();
            return read.Task;
        };
        var percents = new List<int?>();
        update.Progressed += () => percents.Add(update.Percent);
        var start = update.AtStartAsync(Token);
        await shown.Task.WaitAsync(TimeSpan.FromSeconds(20), Token);
        Assert.Equal((OwnUpdateStage.Updating, "2.0.1", false), (update.Stage, update.NewVersion, update.CanGiveWay));
        Assert.Equal(100, percents[^1]);
        Assert.Equal("old", File.ReadAllText(_executable));
        Assert.Empty(_restarts);
        read.SetResult();
        Assert.True(await start.WaitAsync(TimeSpan.FromSeconds(20), Token));
        Assert.Single(_restarts);
    }

    [Fact]
    public async Task AMatchThatBeginsWhileTheyReadStopsTheUpdate()
    {
        Released("v2.0.1");
        var update = Create();
        update.Shown = () =>
        {
            _inUse = true;
            return Task.CompletedTask;
        };
        Assert.False(await update.AtStartAsync(Token));
        Assert.Equal(OwnUpdateStage.Waiting, update.Stage);
        Assert.Equal("old", File.ReadAllText(_executable));
        Assert.True(await update.NowAsync(Token, evenInUse: true));
    }

    [Fact]
    public async Task NotNowLetsThePlayerGoOnAndTheUpdateComesLater()
    {
        Released("v2.0.1");
        var update = Create();
        _github.ExeStatus = HttpStatusCode.NotFound;
        await update.AtStartAsync(Token);
        (_github.ExeStatus, _github.Hangs) = (HttpStatusCode.OK, true);
        var now = update.NowAsync(Token);
        for (var tries = 0; !update.CanGiveWay && tries < 500; ++tries)
        {
            await Task.Delay(10, Token);
        }

        Assert.True(update.CanGiveWay);
        update.GiveWay();
        Assert.False(await now.WaitAsync(TimeSpan.FromSeconds(20), Token));
        Assert.Equal(OwnUpdateStage.Waiting, update.Stage);
        _github.Hangs = false;
        await TickUntilAsync(update, () => _restarts.Count > 0);
    }

    [Fact]
    public async Task ACopyThatIsNotAPublishedExeNeverUpdatesItself()
    {
        Released("v2.0.1");
        var update = Create(executable: null);
        Assert.False(update.ByItself);
        Assert.False(await update.AtStartAsync(Token));
        await TickAsync(update, 60);
        Assert.Empty(_restarts);
        Assert.Equal(0, _github.Questions);
    }

    [Fact]
    public async Task TheHostRestartsBeforeTheBackendAndTheServersStart()
    {
        Released("v2.0.1");
        await using var host = new LauncherHost(new LauncherPaths(_folder.Combine("data")), new HttpClient(_github, disposeHandler: false),
            github => new LauncherUpdater(github, new Version(2, 0, 0), _executable, _log.Add));
        var restarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Update.Restart = (_, _) =>
        {
            restarted.SetResult();
            return Task.CompletedTask;
        };

        host.Start();
        await restarted.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
        while (host.CheckingForUpdates)
        {
            await Task.Delay(10, Token);
        }

        Assert.False(host.AnythingRunning);
        Assert.False(host.Backend.Running);
        Assert.Equal((1, 1), (_github.Questions, _github.Downloads)); // nor was anything else fetched
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.PlayAsync("Player"));
    }

    [Fact]
    public async Task AnOpenLauncherAsksGitHubOnceAnHour()
    {
        Released("v2.0.0");
        var update = Create();
        await update.AtStartAsync(Token);
        for (var minute = 0; minute < 150; ++minute)
        {
            _clock.Now += TimeSpan.FromMinutes(1);
            update.Tick(Token);
            await Task.Delay(5, Token);
        }

        Assert.Equal(3, _github.Questions);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class GitHub : HttpMessageHandler
    {
        public string? Tag { get; set; }

        public bool Offline { get; set; }

        public bool Hangs { get; set; }

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public HttpStatusCode ExeStatus { get; set; } = HttpStatusCode.OK;

        public string Sent { get; set; } = "new";

        public Action? OnDownload { get; set; }

        public int Questions { get; private set; }

        public int Downloads { get; private set; }

        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline)
            {
                throw new HttpRequestException("No such host is known");
            }

            if (request.RequestUri!.ToString() == Latest)
            {
                ++Questions;
                var digest = Convert.ToHexStringLower(SHA256.HashData("new"u8));
                return Tag is null ? new(HttpStatusCode.NotFound) : new(Status)
                {
                    Content = new StringContent($$"""{"tag_name":"{{Tag}}","assets":[{"name":"CoreLauncher.exe","size":3,"digest":"sha256:{{digest}}","browser_download_url":"{{Exe}}"}]}""", Encoding.UTF8, "application/json"),
                };
            }

            ++Downloads;
            Asked.TrySetResult();
            if (Hangs)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            OnDownload?.Invoke();
            return new(ExeStatus) { Content = new StringContent(Sent) };
        }
    }
}
