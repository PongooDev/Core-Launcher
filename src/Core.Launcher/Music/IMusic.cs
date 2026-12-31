using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// The launcher's music. On/off and volume live in <see cref="LookSettings"/>; it fades and pauses by itself from
/// <see cref="AppActivity"/>. The top bar's note button and Settings use this.
/// </summary>
public interface IMusic
{
    /// <summary>How long Corey's song plays, its fades included.</summary>
    static readonly TimeSpan PartyTime = TimeSpan.FromSeconds(15);

    bool On { get; set; }

    /// <summary>Something is to be heard now.</summary>
    bool Playing { get; }

    /// <summary>Milliseconds until the first strong beat of a track of the launcher's that has just begun; negative once it was, null when there is none to wait for.</summary>
    double? ToBeat { get; }

    /// <summary>0 to 1. Heard at once; saved when the slider is let go (<see cref="SaveVolume"/>).</summary>
    double Volume { get; set; }

    void SaveVolume();

    /// <summary>Fades to Corey's song for <see cref="PartyTime"/>, then back. Silent when the music is off or waiting for a click; a second call during a party does nothing.</summary>
    void Party();

    /// <summary>The launcher closes: a short fade out, over after 0.3 s at most, and nothing plays from then on. Over at once when nothing is heard.</summary>
    Task CloseAsync();

    event Action? Changed;
}

/// <summary>Keeps the settings and plays nothing: for tests and pictures.</summary>
public sealed class SilentMusic : IMusic
{
    private readonly LookStore _look;
    private double _volume;

    public SilentMusic(LookStore look)
    {
        _look = look;
        _volume = look.Current.MusicVolume;
        look.Changed += () => Changed?.Invoke();
    }

    public bool On
    {
        get => _look.Current.Music;
        set => _look.Change(settings => settings.Music = value);
    }

    public bool Playing => false;

    public double? ToBeat => null;

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            Changed?.Invoke();
        }
    }

    public void SaveVolume() => _look.Change(settings => settings.MusicVolume = _volume);

    public void Party()
    {
    }

    public Task CloseAsync() => Task.CompletedTask;

    public event Action? Changed;
}
