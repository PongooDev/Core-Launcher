using System.IO;
using System.Windows.Interop;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// Decides what plays and how loud. Tracks run into each other and never repeat at once. A game's start fades the music
/// out; from then on only a click on the launcher brings it back, until the player leaves for the game again. Every start,
/// stop and change is a fade that begins at what is heard then; only the slider is immediate. Between fades nothing runs but one timer for the track's end.
/// </summary>
public sealed class Jukebox : IMusic
{
    /// <summary>In, when the launcher opens and after a game.</summary>
    public static readonly TimeSpan StartFade = TimeSpan.FromSeconds(2.5);
    /// <summary>Out, as the game's window comes up.</summary>
    public static readonly TimeSpan GameFade = TimeSpan.FromSeconds(4);
    /// <summary>Out as the window is minimized; <see cref="BackFade"/> brings it back, also after Corey's song.</summary>
    public static readonly TimeSpan HideFade = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan BackFade = TimeSpan.FromSeconds(2);
    /// <summary>The player's own switch, both ways.</summary>
    public static readonly TimeSpan SwitchFade = TimeSpan.FromSeconds(0.4);
    /// <summary>Between two tracks.</summary>
    public static readonly TimeSpan TrackFade = TimeSpan.FromSeconds(2);
    /// <summary>The most a closing launcher waits for the music.</summary>
    public static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(0.3);
    private static readonly TimeSpan CloseFade = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan PartyFade = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(25);

    /// <summary>A busy window comes late to a step: the fade then takes a little longer rather than jump.</summary>
    private static readonly TimeSpan MostStep = TimeSpan.FromMilliseconds(100);

    /// <summary>The first full beat of track1 to track4, measured: it is at the same place in all of them.</summary>
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(4);

    public static readonly TimeSpan BrokenFor = TimeSpan.FromMinutes(10);

    private const int KeyDown = 0x100, MouseFirst = 0x201, MouseLast = 0x20E, FrameMouseFirst = 0xA1, FrameMouseLast = 0xA9;

    private readonly LookStore _look;
    private readonly AppActivity _activity;
    private readonly ITracks _tracks;
    private readonly Func<ISound> _open;
    private readonly IUiClock _clock;
    private readonly Random _random;
    private readonly Action<string> _log;
    private readonly List<Voice> _voices = [];
    /// <summary>What didn't play, and when it is tried again: a drive may be back by then, or another program done with the file.</summary>
    private readonly Dictionary<string, TimeSpan> _broken = new(StringComparer.OrdinalIgnoreCase);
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
    /// <summary>The track that takes over once it is open.</summary>
    private Voice? _next;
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
            Follow(SwitchFade, StartFade);
        });
    }

    public static Jukebox Create(LookStore look, AppActivity activity, LauncherHost host) => new(look, activity,
        new Tracks(Path.Combine(host.Paths.Root, "Cache", "Music"), host.Paths.OwnMusic, () => look.Current.OwnMusic, host.Log.Write),
        () => new MediaSound(), new UiClock(System.Windows.Threading.DispatcherPriority.Normal), Random.Shared, host.Log.Write);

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
            Follow(TimeSpan.Zero, SwitchFade);
        }
    }

    public event Action? Changed;

    /// <summary>
    /// When a track starts giving way to the next, counted from its end, and how long that takes. Measured: track2 and track3
    /// fade out by themselves in their last 4 s, track4's finale lasts until 5 s before its end, track1 just stops.
    /// </summary>
    public static (TimeSpan Before, TimeSpan Fade) Ending(TimeSpan length) => length < TimeSpan.FromSeconds(12) ? (length / 4, length / 5) : (TimeSpan.FromSeconds(5.5), TrackFade);

    /// <summary>How loud a fade is, 0 to 1, when <paramref name="part"/> of its time is over. It starts and ends softly, and two that cross are as loud together as one.</summary>
    public static double Loudness(double part) => Math.Sin(Ease(part) * Math.PI / 2);

    private static double Ease(double part) => part * part * (3 - 2 * part);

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
        DropNext();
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

        _party = new Voice(_open(), song) { Ready = voice => FadeTo(voice, 1, TimeSpan.FromSeconds(0.5)) };
        Open(_party, file);
        _partyEnd = _clock.After(IMusic.PartyTime - PartyFade, EndParty);
    }

    /// <summary>The player clicked or typed somewhere in the launcher.</summary>
    internal void Clicked()
    {
        if (_held && _left)
        {
            _held = false;
            Follow(GameFade, StartFade);
        }
    }

    public Task CloseAsync()
    {
        _started = false;
        if (!_voices.Any(voice => voice.Level > 0))
        {
            return Task.CompletedTask;
        }

        _playing = false;
        Silence(CloseFade, forget: true);
        var closed = new TaskCompletionSource();
        _clock.After(CloseWait, () =>
        {
            _fading?.Dispose();
            _voices.ToList().ForEach(voice => Rest(voice, false));
            closed.SetResult();
        });
        return closed.Task;
    }

    private void OnLook()
    {
        if (_announcedOn != On)
        {
            _announcedOn = On;
            // Off and on again is also how somebody asks for another try.
            _broken.Clear();
            Changed?.Invoke();
        }

        Follow(SwitchFade, SwitchFade);
    }

    private void OnActivity()
    {
        if (_activity.GameRunning && !_activity.Focused)
        {
            (_held, _left) = (true, true);
        }

        Follow(_activity.GameRunning ? GameFade : HideFade, BackFade);
    }

    private void OnGameStarted()
    {
        // A click that still follows when the game's window is up is not coming back to the launcher.
        (_held, _left) = (true, !_activity.Focused);
        Follow(GameFade, StartFade);
    }

    private void Follow(TimeSpan fadeOut, TimeSpan fadeIn)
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
            Resume(fadeIn);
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
            StartTrack(fadeIn);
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
        DropNext();
        foreach (var voice in _voices.ToArray())
        {
            // Until it is quiet it is still the track: whoever comes back meanwhile hears it swell again.
            var stays = voice == _track && !forget;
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
            var name = Shuffle.Next([.. _tracks.Names().Where(track => !IsBroken(track))], _last, _random);
            if (name is null)
            {
                if (_broken.Count > 0)
                {
                    _ending?.Dispose();
                    _ending = _clock.After(BrokenFor, () => NextTrack(StartFade));
                }

                return;
            }

            var file = await _tracks.FileAsync(name);
            if (turn != _turn)
            {
                return;
            }

            if (file is null)
            {
                _broken[name] = _clock.Now + BrokenFor;
                continue;
            }

            var first = !_opened;
            (_opened, _last) = (true, name);
            _next = new Voice(_open(), name) { Ready = voice => TakeOver(voice, fade) };
            Open(_next, file);
            if (first)
            {
                _look.Change(look => look.LastTrack = name);
            }

            return;
        }
    }

    /// <summary>Opening takes the player a moment, so <see cref="Voice.Ready"/> starts the fades: neither a gap nor a start in the middle of one.</summary>
    private void Open(Voice voice, string file)
    {
        _voices.Add(voice);
        voice.Sound.Opened += () =>
        {
            var ready = voice.Ready;
            voice.Ready = null;
            ready?.Invoke(voice);
            AwaitEnd(voice);
        };
        voice.Sound.Ended += () => OnEnded(voice);
        voice.Sound.Failed += reason => OnFailed(voice, reason);
        SetVolume(voice);
        voice.Sound.Open(file);
        voice.Sound.Play();
    }

    /// <summary>The next track is open: it comes in while the one before goes.</summary>
    private void TakeOver(Voice voice, TimeSpan fade)
    {
        if (voice != _next)
        {
            return;
        }

        var before = _track;
        (_track, _next) = (voice, null);
        if (before is not null)
        {
            FadeTo(before, 0, fade, () => Rest(before, false));
        }

        FadeTo(voice, 1, fade);
    }

    /// <summary>The track being opened isn't wanted any more; nobody has heard it yet.</summary>
    private void DropNext()
    {
        if (_next is { } next)
        {
            _next = null;
            Rest(next, false);
        }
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
        DropNext();
        StartTrack(fade);
    }

    private void OnEnded(Voice voice)
    {
        if (voice == _track && _playing && !_partying)
        {
            if (_next is null)
            {
                NextTrack(TrackFade);
            }
        }
        else if (voice == _party)
        {
            EndParty();
        }
    }

    private bool IsBroken(string track) => _broken.TryGetValue(track, out var until) && _clock.Now < until;

    private void OnFailed(Voice voice, string reason)
    {
        _log($"Couldn't play {Path.GetFileName(voice.Name)}: {reason}");
        _broken[voice.Name] = _clock.Now + BrokenFor;
        var plays = voice == _track;
        Rest(voice, false);
        if (voice == _party)
        {
            EndParty();
        }
        else if (voice == _next || plays)
        {
            _next = voice == _next ? null : _next;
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
            _track = voice == _track ? null : _track;
            voice.Sound.Close();
        }
    }

    /// <summary>From wherever it is now, so a fade the opposite one interrupts turns round without a jump.</summary>
    private void FadeTo(Voice voice, double level, TimeSpan time, Action? done = null)
    {
        (voice.From, voice.To, voice.Moved, voice.Passed, voice.Time, voice.Done) = (voice.Level, level, _clock.Now, TimeSpan.Zero, time, done);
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
        var late = _clock.Now - voice.Moved;
        (voice.Moved, voice.Passed) = (_clock.Now, voice.Passed + (late < MostStep ? late : MostStep));
        var part = voice.Time > TimeSpan.Zero ? Math.Clamp(voice.Passed / voice.Time, 0, 1) : 1;
        voice.Level = voice.From + (voice.To - voice.From) * Ease(part);
        SetVolume(voice);
        if (part >= 1)
        {
            voice.Fading = false;
            var done = voice.Done;
            voice.Done = null;
            done?.Invoke();
        }
    }

    /// <summary>The sine (<see cref="Loudness"/>) keeps two crossing tracks as loud together as one; the slider's power makes its low end usable.</summary>
    private void SetVolume(Voice voice) => voice.Sound.Volume = Math.Sin(voice.Level * Math.PI / 2) * Math.Pow(_volume, 1.5);

    private sealed class Voice(ISound sound, string name)
    {
        public ISound Sound { get; } = sound;

        public string Name { get; } = name;

        public double Level { get; set; }

        public double From { get; set; }

        public double To { get; set; }

        /// <summary>When it was last moved, and how much of <see cref="Time"/> it has had by then.</summary>
        public TimeSpan Moved { get; set; }

        public TimeSpan Passed { get; set; }

        public TimeSpan Time { get; set; }

        public Action? Done { get; set; }

        public bool Fading { get; set; }

        /// <summary>What to do once it is open.</summary>
        public Action<Voice>? Ready { get; set; }
    }
}
