using System.Windows.Threading;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>The music's rules, played on sounds that make none and a clock turned by hand.</summary>
public sealed class JukeboxTests : IDisposable
{
    private const string Song = "party.mp3";

    private readonly TempFolder _folder = new();
    private readonly FakeClock _clock = new();
    private readonly List<FakeSound> _sounds = [];
    private readonly FakeTracks _tracks = new();
    private readonly AppActivity _activity;
    private readonly LookStore _look;
    private readonly Jukebox _music;

    public JukeboxTests()
    {
        _look = new LookStore(_folder.Combine("look.json"));
        _look.Change(look => (look.MusicVolume, look.LastTrack) = (1, "b"));
        _activity = new AppActivity(_look);
        _activity.SetFocused(true);
        _music = new Jukebox(_look, _activity, _tracks, () =>
        {
            var sound = new FakeSound(_clock, _tracks);
            _sounds.Add(sound);
            return sound;
        }, _clock, new Random(5), _ => { });
    }

    private FakeSound[] Heard => [.. _sounds.Where(sound => sound is { Playing: true, Volume: > 0.001 })];

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void TheFirstTrackIsNotTheLastTimesAndFadesIn()
    {
        _clock.Turn(1);
        var first = Assert.Single(Heard);
        Assert.NotEqual("b", first.Name);
        Assert.InRange(first.Volume, 0.01, 0.4);
        Assert.Equal(first.Name, _look.Current.LastTrack);

        _clock.Turn(4);
        Assert.Equal(1, first.Volume, 3);
    }

    [Theory]
    [InlineData(144, 129, 137)]
    [InlineData(57, 52, 56)]
    public void ATrackGivesWayToTheNextBeforeItEnds(double length, double begins, double over)
    {
        _tracks.Length = TimeSpan.FromSeconds(length);
        _clock.Turn(0.7 + begins - 0.2);
        var first = Assert.Single(Heard);
        Assert.Equal(1, first.Volume, 3);

        _clock.Turn((over - begins) / 2 + 0.2);
        Assert.Equal(2, Heard.Length);
        // Neither a dip nor a bump where they cross.
        Assert.InRange(Heard.Sum(sound => sound.Volume * sound.Volume), 0.95, 1.05);

        _clock.Turn((over - begins) / 2 + 0.2);
        Assert.True(first.Closed);
        Assert.NotEqual(first.Name, Assert.Single(Heard).Name);
    }

    [Fact]
    public void NeverTheSameTrackTwiceInARow()
    {
        _tracks.Length = TimeSpan.FromSeconds(30);
        _clock.Turn(5000);

        Assert.True(_sounds.Count > 150);
        Assert.All(_sounds.Zip(_sounds.Skip(1)), pair => Assert.NotEqual(pair.First.Name, pair.Second.Name));
        Assert.Equal(["a", "b", "c"], _sounds.Select(sound => sound.Name).Distinct().Order());
        Assert.True(_sounds.Count(sound => !sound.Closed) <= 2);
    }

    [Fact]
    public void AGameFadesItOutAndOnlyAClickBackOnTheLauncherBringsItBack()
    {
        _clock.Turn(10);
        _activity.SetGameRunning(true);
        _clock.Turn(2);
        Assert.InRange(Assert.Single(Heard).Volume, 0.3, 0.9);
        _clock.Turn(3);
        Assert.Empty(Heard);
        Assert.True(_sounds.All(sound => sound.Closed));
        Assert.Equal(0, _clock.Waiting);

        // A second click on Play while the game loads isn't coming back.
        _music.Clicked();
        _clock.Turn(5);
        Assert.Empty(Heard);

        // Nor is a window that comes to the front by itself.
        _activity.SetFocused(false);
        _activity.SetFocused(true);
        _clock.Turn(5);
        Assert.Empty(Heard);

        _music.Clicked();
        _clock.Turn(5);
        Assert.Single(Heard);

        // Back in the game.
        _activity.SetFocused(false);
        _clock.Turn(5);
        Assert.Empty(Heard);
    }

    [Fact]
    public void AfterTheGameItStaysQuietUntilTheLauncherIsClicked()
    {
        _clock.Turn(10);
        _activity.SetGameRunning(true);
        _activity.SetFocused(false);
        _clock.Turn(100);
        _activity.SetGameRunning(false);
        _activity.SetFocused(true);
        _clock.Turn(100);
        Assert.Empty(Heard);

        _music.Clicked();
        _clock.Turn(5);
        Assert.Single(Heard);
    }

    [Fact]
    public void MinimizedItWaitsWithoutATimerAndGoesOnWhereItWas()
    {
        _clock.Turn(20);
        var track = Assert.Single(Heard);
        _activity.SetMinimized(true);
        _clock.Turn(2);
        var at = track.Position;
        Assert.Empty(Heard);
        Assert.Equal(0, _clock.Waiting);
        _clock.Turn(500);
        Assert.Equal(at, track.Position);

        _activity.SetMinimized(false);
        _clock.Turn(3);
        Assert.Same(track, Assert.Single(Heard));
        Assert.Equal(1, track.Volume, 3);
    }

    [Fact]
    public void OffIsRememberedAndQuietAtOnceAlsoInAParty()
    {
        _clock.Turn(5);
        _music.Party();
        _clock.Turn(3);
        Assert.Equal(Song, Assert.Single(Heard).Name);

        _music.On = false;
        _clock.Turn(0.8);
        Assert.Empty(Heard);
        Assert.False(new LookStore(_folder.Combine("look.json")).Current.Music);

        _music.Party();
        _clock.Turn(30);
        Assert.Empty(Heard);

        _music.On = true;
        _clock.Turn(3);
        Assert.NotEqual(Song, Assert.Single(Heard).Name);
    }

    [Fact]
    public void APartyIsShortAndTheTrackGoesOnAfterIt()
    {
        _clock.Turn(20);
        var track = Assert.Single(Heard);
        _music.Party();
        _clock.Turn(5);
        _music.Party();
        Assert.Equal(Song, Assert.Single(Heard).Name);
        Assert.False(track.Playing);

        _clock.Turn(12);
        Assert.Same(track, Assert.Single(Heard));
        Assert.Single(_sounds, sound => sound.Name == Song);
    }

    [Fact]
    public void TheSliderIsHeardAtOnceAndSavedWhenLetGo()
    {
        _clock.Turn(5);
        _music.Volume = 0.25;
        Assert.Equal(0.125, Assert.Single(Heard).Volume, 3);
        Assert.Equal(1, _look.Current.MusicVolume);
        _music.SaveVolume();
        Assert.Equal(0.25, _look.Current.MusicVolume);

        _music.Volume = 0;
        _clock.Turn(0.1);
        Assert.DoesNotContain(_sounds, sound => sound.Playing);
        _music.Volume = 0.5;
        _clock.Turn(3);
        Assert.Single(Heard);
    }

    [Fact]
    public void FilesThatDontPlayAreSkippedAndNotTriedForever()
    {
        _tracks.Missing.Add("a");
        _clock.Turn(5);
        var played = Assert.Single(Heard);
        Assert.Equal("c", played.Name);
        played.Fail();
        _clock.Turn(5);
        Assert.Equal("b", Assert.Single(Heard).Name);
        _sounds[^1].Fail();
        _clock.Turn(100);
        Assert.Empty(Heard);
        Assert.Equal(2, _sounds.Count);
    }

    [Fact]
    public async Task EveryTrackInsideTheExeUnpacksAndTheOwnFolderJoinsIn()
    {
        var own = _folder.Combine("Music");
        Directory.CreateDirectory(own);
        File.WriteAllBytes(Path.Combine(own, "mine.mp3"), [1]);
        File.WriteAllBytes(Path.Combine(own, "cover.jpg"), [1]);
        var ownToo = false;
        var tracks = new Tracks(_folder.Combine("Cache"), own, () => ownToo, Assert.Fail);

        Assert.True(tracks.Names().Count >= 3);
        Assert.DoesNotContain(tracks.Party, tracks.Names());
        foreach (var name in tracks.Names().Append(tracks.Party!))
        {
            Assert.True(new FileInfo((await tracks.FileAsync(name))!).Length > 100_000);
        }

        ownToo = true;
        var mine = Assert.Single(tracks.Names(), Path.IsPathRooted);
        Assert.Equal(mine, await tracks.FileAsync(mine));
    }

    /// <summary>Windows' own player on a real track, muted by volume 0: it opens, knows its length and moves on.</summary>
    [Fact]
    public async Task WindowsPlaysTheUnpackedTrack()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CORE_MEDIA_TESTS") == "1", "CORE_MEDIA_TESTS isn't set");
        var file = await new Tracks(_folder.Combine("Cache"), "", () => false, Assert.Fail).FileAsync("track3.mp3");
        TimeSpan? length = null;
        TimeSpan position = default;
        string? failed = null;
        var ui = new Thread(() =>
        {
            var frame = new DispatcherFrame();
            var sound = new MediaSound();
            sound.Opened += () => length = sound.Length;
            sound.Failed += reason => failed = reason;
            sound.Open(file!);
            sound.Play();
            _ = new UiClock().After(TimeSpan.FromSeconds(3), () =>
            {
                position = sound.Position;
                sound.Close();
                frame.Continue = false;
            });
            Dispatcher.PushFrame(frame);
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        Assert.Null(failed);
        Assert.InRange(length!.Value.TotalSeconds, 56, 59);
        Assert.InRange(position.TotalSeconds, 0.5, 3.5);
    }

    private sealed class FakeTracks : ITracks
    {
        public TimeSpan Length { get; set; } = TimeSpan.FromMinutes(3);

        public HashSet<string> Missing { get; } = [];

        public string? Party => Song;

        public IReadOnlyList<string> Names() => ["a", "b", "c"];

        public Task<string?> FileAsync(string name) => Task.FromResult(Missing.Contains(name) ? null : name);
    }

    private sealed class FakeSound(FakeClock clock, FakeTracks tracks) : ISound
    {
        private TimeSpan _before;
        private TimeSpan _since;

        public string Name { get; private set; } = "";

        public bool Playing { get; private set; }

        public bool Closed { get; private set; }

        public TimeSpan? Length => tracks.Length;

        public TimeSpan Position => Playing ? _before + clock.Now - _since : _before;

        public double Volume { get; set; }

        public void Open(string path) => Name = path;

        public void Play()
        {
            (_since, Playing) = (Playing ? _since : clock.Now, true);
            Opened?.Invoke();
        }

        public void Pause() => (_before, Playing) = (Position, false);

        public void Close() => (Playing, Closed) = (false, true);

        public void Fail() => Failed?.Invoke("broken");

        public event Action? Opened;

        public event Action? Ended
        {
            add { }
            remove { }
        }

        public event Action<string>? Failed;
    }
}
