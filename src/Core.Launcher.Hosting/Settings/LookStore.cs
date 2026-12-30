using System.Text.Json;

namespace Core.Launcher.Hosting.Settings;

/// <summary>Keeps <see cref="LookSettings"/> in look.json. Every change is saved at once and announced; used on the UI thread.</summary>
public sealed class LookStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Action<string>? _log;

    public LookStore(string path, Action<string>? log = null)
    {
        _path = path;
        _log = log;
        Current = Load();
    }

    public LookSettings Current { get; }

    public event Action? Changed;

    public void Change(Action<LookSettings> change)
    {
        var before = JsonSerializer.Serialize(Current, Options);
        change(Current);
        Current.MusicVolume = double.IsFinite(Current.MusicVolume) ? Math.Clamp(Current.MusicVolume, 0, 1) : 0;
        var after = JsonSerializer.Serialize(Current, Options);
        if (after == before)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path + ".tmp", after);
            File.Move(_path + ".tmp", _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It still counts until the launcher closes.
            _log?.Invoke($"Couldn't save {_path}: {exception.Message}");
        }

        Changed?.Invoke();
    }

    /// <summary>The saved look, or the defaults: a damaged file is no reason not to open.</summary>
    private LookSettings Load()
    {
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<LookSettings>(File.ReadAllText(_path), Options) is { } saved)
            {
                saved.Theme ??= LookSettings.DefaultTheme;
                saved.LastPicture ??= "";
                saved.LastTrack ??= "";
                saved.NewsSeen ??= "";
                saved.Outfit ??= [];
                saved.Unlocked ??= [];
                saved.MusicVolume = double.IsFinite(saved.MusicVolume) ? Math.Clamp(saved.MusicVolume, 0, 1) : 0;
                return saved;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _log?.Invoke($"Couldn't read {_path}, using the default look: {exception.Message}");
        }

        return new LookSettings();
    }
}
