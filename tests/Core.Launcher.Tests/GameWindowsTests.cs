using Core.Launcher.Hosting.Discord;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Loading until the game's window is there, playing from then on, with starts made up here.</summary>
public sealed class GameWindowsTests
{
    private readonly FakeTime _time = new();
    private readonly HashSet<int> _windows = [];
    private readonly Dictionary<int, Action> _listening = [];
    private readonly GameWindows _games;
    private int _appeared;

    public GameWindowsTests()
    {
        _games = new GameWindows(_windows.Contains, (game, shown) =>
        {
            _listening[game] = shown;
            return new Stop(() => _listening.Remove(game));
        }, _time);
        _games.Appeared += () => ++_appeared;
    }

    [Theory]
    [InlineData(3)]
    [InlineData(60)]
    public void ItLoadsUntilTheWindowIsThere(int seconds)
    {
        _games.Follow(starting: true, []);
        Assert.True(_games.Loading);
        for (var second = 0; second < seconds; ++second)
        {
            _games.Follow(false, [7]);
            Assert.True(_games.Loading && !_games.Playing);
            _time.Now += TimeSpan.FromSeconds(1);
        }

        // Another window of the process than one that counts.
        _listening[7]();
        Assert.True(_games.Loading);
        _windows.Add(7);
        _listening[7]();
        Assert.True(!_games.Loading && _games.Playing && _games.IsShown(7));
        Assert.Equal(1, _appeared);
        Assert.Empty(_listening);

        // A game whose window goes for a moment (another resolution) doesn't load again.
        _windows.Clear();
        _games.Follow(false, [7]);
        Assert.True(_games.Playing);
        _games.Follow(false, []);
        Assert.False(_games.Loading || _games.Playing);
    }

    [Theory]
    [InlineData("SplashScreenClass", false)]
    [InlineData("ConsoleWindowClass", false)]
    [InlineData("#32770", false)]
    [InlineData("UnrealWindow", true)]
    [InlineData("", true)]
    public void TheSplashPictureIsNotTheGameYet(string name, bool game) => Assert.Equal(game, GameWindows.IsGameWindow(name));

    [Fact]
    public void AStartThatFailsEndsTheLoadingAndNeverPlays()
    {
        _games.Follow(true, []);
        _games.Follow(false, []);
        Assert.False(_games.Loading || _games.Playing);

        _games.Follow(true, []);
        _games.Follow(false, [7]);
        _games.Follow(false, []);
        Assert.False(_games.Loading || _games.Playing);
        Assert.Empty(_listening);
        Assert.Equal(0, _appeared);
    }

    [Fact]
    public void AWindowThatIsNeverFoundCountsAfterAWhile()
    {
        _games.Follow(false, [7]);
        _time.Now += GameWindows.GivesUp - TimeSpan.FromSeconds(1);
        _games.Follow(false, [7]);
        Assert.True(_games.Loading);
        _time.Now += TimeSpan.FromSeconds(1);
        _games.Follow(false, [7]);
        Assert.True(_games.Playing && !_games.Loading);
    }

    [Fact]
    public void ASecondGameLoadsWhileTheFirstIsPlayed()
    {
        _windows.Add(7);
        _games.Follow(false, [7]);
        _games.Follow(true, [7]);
        _games.Follow(false, [7, 8]);
        Assert.True(_games.Playing && !_games.Loading && !_games.IsShown(8));
        // The first is closed: now the launcher waits for the second.
        _games.Follow(false, [8]);
        Assert.True(_games.Loading && !_games.Playing);
    }

    [Fact]
    public void StartedAndEndedAreOnlyForGamesThatHadAWindow()
    {
        using var folder = new TempFolder();
        var activity = new AppActivity(new LookStore(folder.Combine("look.json")));
        var told = new List<string>();
        activity.GameStarted += () => told.Add("started");
        activity.GameEnded += () => told.Add("ended");
        activity.SetGame(true, false);
        Assert.True(activity.GameLoading && activity.Awake);
        activity.SetGame(false, false);
        Assert.Empty(told);
        activity.SetGame(true, false);
        activity.SetGame(false, true);
        Assert.False(activity.GameLoading || activity.Awake);
        activity.SetGame(true, true);
        Assert.False(activity.GameLoading);
        activity.SetGame(false, false);
        Assert.Equal(["started", "ended"], told);
    }

    [Fact]
    public void DiscordSaysStartingUntilThen()
    {
        Assert.Equal(PresenceStage.Starting, PresenceText.Stage(default, backendCanSay: false, wasOnline: false, hasWindow: false));
        Assert.Equal(PresenceStage.Playing, PresenceText.Stage(default, backendCanSay: false, wasOnline: false, hasWindow: true));
    }

    private sealed class Stop(Action stop) : IDisposable
    {
        public void Dispose() => stop();
    }

    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }
}
