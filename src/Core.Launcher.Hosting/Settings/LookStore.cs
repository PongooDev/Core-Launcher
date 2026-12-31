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
            using (var file = new FileStream(_path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(System.Text.Encoding.UTF8.GetBytes(after));
                // As the settings (SettingsStore.Save): without it a power cut can leave an empty file.
                file.Flush(flushToDisk: true);
            }

            File.Move(_path + ".tmp", _path, overwrite: true);
            File.Copy(_path, _path + ".bak", overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It still counts until the launcher closes.
            _log?.Invoke($"Couldn't save {_path}: {exception.Message}");
        }

        Changed?.Invoke();
    }

    /// <summary>The saved look, else its copy (the streak and the outfits are in it), else the defaults: a damaged file is no reason not to open.</summary>
    private LookSettings Load() => Read(_path) ?? Read(_path + ".bak") ?? new LookSettings();

    private LookSettings? Read(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<LookSettings>(File.ReadAllText(path), Options) is { } saved)
            {
                saved.Theme ??= LookSettings.DefaultTheme;
                saved.LastPicture ??= "";
                saved.LastTrack ??= "";
                saved.NewsSeen ??= "";
                saved.Outfit ??= [];
                saved.Unlocked ??= [];
                saved.LastPlayed ??= [];
                saved.ProblemsTold ??= [];
                saved.MusicVolume = double.IsFinite(saved.MusicVolume) ? Math.Clamp(saved.MusicVolume, 0, 1) : 0;
                return saved;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _log?.Invoke($"Couldn't read {path}: {exception.Message}");
        }

        return null;
    }
}
