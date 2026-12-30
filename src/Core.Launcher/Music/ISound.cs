using System.Windows.Media;

namespace Core.Launcher;

/// <summary>One music file being played.</summary>
public interface ISound
{
    /// <summary>Null until it is known.</summary>
    TimeSpan? Length { get; }

    TimeSpan Position { get; }

    /// <summary>How loud, 0 to 1.</summary>
    double Volume { set; }

    void Open(string path);

    void Play();

    void Pause();

    void Close();

    /// <summary>It is open and its length is known.</summary>
    event Action? Opened;

    event Action? Ended;

    event Action<string>? Failed;
}

/// <summary>Windows' own player. On a Windows without its media parts (the N editions) it fails, and the launcher stays quiet.</summary>
public sealed class MediaSound : ISound
{
    private readonly MediaPlayer _player = new() { Volume = 0 };

    public MediaSound()
    {
        _player.MediaOpened += (_, _) => Opened?.Invoke();
        _player.MediaEnded += (_, _) => Ended?.Invoke();
        _player.MediaFailed += (_, e) => Failed?.Invoke(e.ErrorException?.Message ?? "unknown error");
    }

    public TimeSpan? Length => _player.NaturalDuration is { HasTimeSpan: true } duration ? duration.TimeSpan : null;

    public TimeSpan Position => _player.Position;

    public double Volume
    {
        set => _player.Volume = value;
    }

    public void Open(string path) => _player.Open(new Uri(path));

    public void Play() => _player.Play();

    public void Pause() => _player.Pause();

    public void Close()
    {
        _player.Stop();
        _player.Close();
    }

    public event Action? Opened;

    public event Action? Ended;

    public event Action<string>? Failed;
}
