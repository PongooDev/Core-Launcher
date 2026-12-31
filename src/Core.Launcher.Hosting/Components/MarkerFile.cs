using System.Text.Json;

namespace Core.Launcher.Hosting.Components;

/// <summary>A small JSON file that says what is installed. It is read again only when it changed: the window asks every second.</summary>
internal sealed class MarkerFile<T>(string path) where T : class
{
    // One reference, so threads that ask at the same time never see half of it.
    private Reading? _last;

    /// <summary>Null when there is none. Throws what reading and parsing it throws.</summary>
    public T? Read()
    {
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            return null;
        }

        var (time, size) = (file.LastWriteTimeUtc, file.Length);
        if (_last is not { } last || last.Time != time || last.Size != size)
        {
            _last = last = new Reading(time, size, JsonSerializer.Deserialize<T>(File.ReadAllText(path)));
        }

        return last.Value;
    }

    private sealed record Reading(DateTime Time, long Size, T? Value);
}
