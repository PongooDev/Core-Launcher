using System.IO;
using System.Windows.Interop;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// Decides what plays and how loud. Tracks run into each other and never repeat at once. A game's start fades the music
/// out; from then on only a click on the launcher brings it back, until the player leaves for the game again. Between
/// fades nothing runs but one timer for the track's end.
/// </summary>
public sealed class Jukebox : IMusic
{
    public static readonly TimeSpan StartFade = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan GameFade = TimeSpan.FromSeconds(4);
    public static readonly TimeSpan BackFade = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan SwitchFade = TimeSpan.FromSeconds(0.6);
    private static readonly TimeSpan PartyFade = TimeSpan.FromSeconds(1.2);
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(40);

    /// <summary>The first full beat of track1 to track3, measured: it is at the same place in all three.</summary>
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(4);

    private const int KeyDown = 0x100, MouseFirst = 0x201, MouseLast = 0x20E, FrameMouseFirst = 0xA1, FrameMouseLast = 0xA9;

    private readonly LookStore _look;
    private readonly AppActivity _activity;
    private readonly ITracks _tracks;
    private readonly Func<ISound> _open;
    private readonly IUiClock _clock;
    private readonly Random _random;
    private readonly Action<string> _log;
    private readonly List<Voice> _voices = [];
    private readonly HashSet<string> _broken = new(StringComparer.OrdinalIgnoreCase);
    private double _volume;
    private bool _announcedOn;
    private bool _started;
    private bool _playing;
    private bool _held;
    private bool _left;
    private bool _listening;
    /// <summary>A track has played since the launcher opened.</summary>
    private bool _opened;
    private string? _last;
    private Voice? _track;
    private Voice? _party;
    private bool _partying;
    private IDisposable? _ending;
    private IDisposable? _partyEnd;
    private IDisposable? _fading;

    /// <summary>Counts up whenever a file that is still being fetched is no longer wanted.</summary>
    private int _turn;

    public Jukebox(LookStore look, AppActivity activity, ITracks tracks, Func<ISound> open, IUiClock clock, Random random, Action<string> log)
    {
        (_look, _activity, _tracks, _open, _clock, _random, _log) = (look, activity, tracks, open, clock, random, log);
        _volume = look.Current.MusicVolume;
        _announcedOn = look.Current.Music;
        _last = look.Current.LastTrack;
        look.Changed += OnLook;
        activity.Changed += OnActivity;
        activity.GameStarted += OnGameStarted;
        activity.GameEnded += () => _left = true;
        // The window comes first; the player's parts load after it.
        clock.After(TimeSpan.FromMilliseconds(700), () =>
        {
            _started = true;
            Follow(SwitchFade);
        });
    }

    public static Jukebox Create(LookStore look, AppActivity activity, LauncherHost host) => new(look, activity,
        new Tracks(Path.Combine(host.Paths.Root, "Cache", "Music"), host.Paths.OwnMusic, () => look.Current.OwnMusic, host.Log.Write),
        () => new MediaSound(), new UiClock(), Random.Shared, host.Log.Write);

    public bool On
    {
        get => _look.Current.Music;
        set => _look.Change(settings => settings.Music = value);
    }

    public bool Playing => _playing;

    public double? ToBeat => _playing && !_partying && _track is { Sound.Length: not null } track && !Path.IsPathRooted(track.Name) ? (Beat - track.Sound.Position).TotalMilliseconds : null;

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
            _voices.ForEach(SetVolume);
            Changed?.Invoke();
            Follow(TimeSpan.Zero);
        }
    }

    public event Action? Changed;

    /// <summary>When a track starts giving way to the next, counted from its end, and how long that takes.</summary>
    public static (TimeSpan Before, TimeSpan Fade) Ending(TimeSpan length) => length < TimeSpan.FromSeconds(12) ? (length / 4, length / 5)
        : length < TimeSpan.FromSeconds(90) ? (TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(4))
        : (TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(8));

    public void SaveVolume() => _look.Change(settings => settings.MusicVolume = _volume);

    public async void Party()
    {
        if (!_playing || _partying || _tracks.Party is not { } song)
        {
            return;
        }

        _partying = true;
        var turn = ++_turn;
        _ending?.Dispose();
        foreach (var voice in _voices.ToArray())
        {
            var stays = voice == _track;
            FadeTo(voice, 0, PartyFade, () => Rest(voice, stays));
        }

        var file = await _tracks.FileAsync(song);
        if (turn != _turn)
        {
            return;
        }

        if (file is null)
        {
            EndParty();
            return;
        }

        _party = Start(song, file, TimeSpan.FromSeconds(0.5));
        _partyEnd = _clock.After(IMusic.PartyTime - PartyFade, EndParty);
    }

    /// <summary>The player clicked or typed somewhere in the launcher.</summary>
    internal void Clicked()
    {
        if (_held && _left)
        {
            _held = false;
            Follow(GameFade);
        }
    }

    private void OnLook()
    {
        if (_announcedOn != On)
        {
            _announcedOn = On;
            Changed?.Invoke();
        }

        Follow(SwitchFade);
    }

    private void OnActivity()
    {
        if (_activity.GameRunning && !_activity.Focused)
        {
            (_held, _left) = (true, true);
        }

        Follow(_activity.GameRunning ? GameFade : SwitchFade);
    }

    private void OnGameStarted()
    {
        // The click on Play, and those that follow while the game is still loading, are not coming back to the launcher.
        (_held, _left) = (true, !_activity.Focused);
        Follow(GameFade);
    }

    private void Follow(TimeSpan fadeOut)
    {
        Listen(_held);
        var play = _started && On && _volume > 0 && !_held && !_activity.Minimized;
        if (play == _playing)
        {
            return;
        }

        _playing = play;
        if (play)
        {
            Resume(BackFade);
        }
        else
        {
            Silence(fadeOut, _activity.GameRunning);
        }
    }

    /// <summary>Messages reach this before any window of the launcher, its title bar included. Listened to only while waiting for a click.</summary>
    private void Listen(bool on)
    {
        if (on == _listening)
        {
            return;
        }

        _listening = on;
        if (on)
        {
            ComponentDispatcher.ThreadFilterMessage += OnMessage;
        }
        else
        {
            ComponentDispatcher.ThreadFilterMessage -= OnMessage;
        }
    }

    private void OnMessage(ref MSG message, ref bool handled)
    {
        if (message.message is KeyDown or >= MouseFirst and <= MouseLast or >= FrameMouseFirst and <= FrameMouseLast)
        {
            Clicked();
        }
    }

    private void Resume(TimeSpan fadeIn)
    {
        if (_track is not { } track)
        {
            StartTrack(StartFade);
            return;
        }

        track.Sound.Play();
        FadeTo(track, 1, fadeIn);
        AwaitEnd(track);
    }

    /// <param name="forget">Closes the track, so nothing of the player stays loaded during a game; otherwise it goes on later.</param>
    private void Silence(TimeSpan fade, bool forget)
    {
        ++_turn;
        _ending?.Dispose();
        _partyEnd?.Dispose();
        (_partying, _party) = (false, null);
        var track = _track;
        if (forget)
        {
            _track = null;
        }

        foreach (var voice in _voices.ToArray())
        {
            var stays = voice == track && !forget;
            FadeTo(voice, 0, fade, () => Rest(voice, stays));
        }
    }

    private void EndParty()
    {
        _partyEnd?.Dispose();
        if (_party is { } party)
        {
            _party = null;
            FadeTo(party, 0, PartyFade, () => Rest(party, false));
        }

        _partying = false;
        Resume(BackFade);
    }

    private async void StartTrack(TimeSpan fade)
    {
        var turn = ++_turn;
        while (true)
        {
            var name = Shuffle.Next([.. _tracks.Names().Where(track => !_broken.Contains(track))], _last, _random);
            if (name is null)
            {
                return;
            }

            var file = await _tracks.FileAsync(name);
            if (turn != _turn)
            {
                return;
            }

            if (file is null)
            {
                _broken.Add(name);
                continue;
            }

            var first = !_opened;
            (_opened, _last) = (true, name);
            _track = Start(name, file, fade);
            AwaitEnd(_track);
            if (first)
            {
                _look.Change(look => look.LastTrack = name);
            }

            return;
        }
    }

    private Voice Start(string name, string file, TimeSpan fade)
    {
        var voice = new Voice(_open(), name);
        _voices.Add(voice);
        voice.Sound.Opened += () => AwaitEnd(voice);
        voice.Sound.Ended += () => OnEnded(voice);
        voice.Sound.Failed += reason => OnFailed(voice, reason);
        SetVolume(voice);
        voice.Sound.Open(file);
        voice.Sound.Play();
        FadeTo(voice, 1, fade);
        return voice;
    }

    /// <summary>Sets the one timer that brings the next track in.</summary>
    private void AwaitEnd(Voice voice)
    {
        if (voice != _track || !_playing || _partying || voice.Sound.Length is not { } length)
        {
            return;
        }

        var (before, fade) = Ending(length);
        _ending?.Dispose();
        _ending = _clock.After(length - before - voice.Sound.Position, () => NextTrack(fade));
    }

    private void NextTrack(TimeSpan fade)
    {
        _ending?.Dispose();
        if (_track is { } old)
        {
            _track = null;
            FadeTo(old, 0, fade, () => Rest(old, false));
        }

        StartTrack(fade);
    }

    private void OnEnded(Voice voice)
    {
        if (voice == _track && _playing && !_partying)
        {
            NextTrack(TimeSpan.Zero);
        }
        else if (voice == _party)
        {
            EndParty();
        }
    }

    private void OnFailed(Voice voice, string reason)
    {
        _log($"Couldn't play {Path.GetFileName(voice.Name)}: {reason}");
        _broken.Add(voice.Name);
        Rest(voice, false);
        if (voice == _party)
        {
            EndParty();
        }
        else if (voice == _track)
        {
            _track = null;
            if (_playing && !_partying)
            {
                StartTrack(StartFade);
            }
        }
    }

    private void Rest(Voice voice, bool stays)
    {
        if (stays)
        {
            voice.Sound.Pause();
        }
        else if (_voices.Remove(voice))
        {
            voice.Sound.Close();
        }
    }

    private void FadeTo(Voice voice, double level, TimeSpan time, Action? done = null)
    {
        (voice.From, voice.To, voice.Since, voice.Time, voice.Done) = (voice.Level, level, _clock.Now, time, done);
        voice.Fading = true;
        if (time <= TimeSpan.Zero)
        {
            Move(voice);
        }

        if (_fading is null && _voices.Any(other => other.Fading))
        {
            _fading = _clock.After(Step, OnStep);
        }
    }

    private void OnStep()
    {
        _fading = null;
        foreach (var voice in _voices.ToArray())
        {
            if (voice.Fading)
            {
                Move(voice);
            }
        }

        if (_fading is null && _voices.Any(voice => voice.Fading))
        {
            _fading = _clock.After(Step, OnStep);
        }
    }

    private void Move(Voice voice)
    {
        var part = voice.Time > TimeSpan.Zero ? Math.Clamp((_clock.Now - voice.Since) / voice.Time, 0, 1) : 1;
        voice.Level = voice.From + (voice.To - voice.From) * part;
        SetVolume(voice);
        if (part >= 1)
        {
            voice.Fading = false;
            var done = voice.Done;
            voice.Done = null;
            done?.Invoke();
        }
    }

    /// <summary>The sine keeps two crossing tracks as loud together as one; the slider's power makes its low end usable.</summary>
    private void SetVolume(Voice voice) => voice.Sound.Volume = Math.Sin(voice.Level * Math.PI / 2) * Math.Pow(_volume, 1.5);

    private sealed class Voice(ISound sound, string name)
    {
        public ISound Sound { get; } = sound;

        public string Name { get; } = name;

        public double Level { get; set; }

        public double From { get; set; }

        public double To { get; set; }

        public TimeSpan Since { get; set; }

        public TimeSpan Time { get; set; }

        public Action? Done { get; set; }

        public bool Fading { get; set; }
    }
}
