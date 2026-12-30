using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// The launcher's music. On/off and volume live in <see cref="LookSettings"/>; it fades and pauses by itself from
/// <see cref="AppActivity"/>. The top bar's note button and Settings use this.
/// </summary>
public interface IMusic
{
    bool On { get; set; }

    /// <summary>0 to 1. Heard at once; saved when the slider is let go (<see cref="SaveVolume"/>).</summary>
    double Volume { get; set; }

    void SaveVolume();

    /// <summary>Fades to Corey's song for about 15 s, then back. Silent when the music is off.</summary>
    void Party();

    event Action? Changed;
}

/// <summary>Stand-in until the player is there: keeps the settings, plays nothing.</summary>
public sealed class SilentMusic(LookStore look) : IMusic
{
    private double _volume = look.Current.MusicVolume;

    public bool On
    {
        get => look.Current.Music;
        set
        {
            look.Change(settings => settings.Music = value);
            Changed?.Invoke();
        }
    }

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            Changed?.Invoke();
        }
    }

    public void SaveVolume() => look.Change(settings => settings.MusicVolume = _volume);

    public void Party()
    {
    }

    public event Action? Changed;
}
