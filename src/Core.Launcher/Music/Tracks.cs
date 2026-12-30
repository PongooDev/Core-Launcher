using System.IO;

namespace Core.Launcher;

/// <summary>What there is to play.</summary>
public interface ITracks
{
    /// <summary>Every track, without Corey's song.</summary>
    IReadOnlyList<string> Names();

    /// <summary>Corey's song, or null when there is none.</summary>
    string? Party { get; }

    /// <summary>The file to play a track from, or null when there is none.</summary>
    Task<string?> FileAsync(string name);
}

/// <summary>
/// The tracks inside the exe and, when the player wants it, the mp3 files in the Music folder. Windows plays files only, so
/// a track is unpacked to the cache folder the first time it is needed.
/// </summary>
public sealed class Tracks(string cache, string ownFolder, Func<bool> ownToo, Action<string> log) : ITracks
{
    private const string Prefix = "Core.Launcher.Assets.Fortnite.";
    private const string PartySong = "funnyguydance.mp3";

    private static readonly string[] Inside = [.. typeof(Tracks).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal) && name.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
        .Select(name => name[Prefix.Length..]).Order()];

    public string? Party => Inside.Contains(PartySong) ? PartySong : null;

    public IReadOnlyList<string> Names()
    {
        var names = Inside.Where(name => name != PartySong);
        return ownToo() ? [.. names, .. Own()] : [.. names];
    }

    /// <summary>The player's own files, by their full path.</summary>
    public IReadOnlyList<string> Own()
    {
        try
        {
            return Directory.Exists(ownFolder) ? [.. Directory.EnumerateFiles(ownFolder, "*.mp3").Order()] : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log($"Couldn't read the Music folder: {exception.Message}");
            return [];
        }
    }

    public Task<string?> FileAsync(string name) => Path.IsPathRooted(name) ? Task.FromResult(File.Exists(name) ? name : null) : Task.Run(() => Unpack(name));

    private string? Unpack(string name)
    {
        try
        {
            using var inside = typeof(Tracks).Assembly.GetManifestResourceStream(Prefix + name);
            if (inside is null)
            {
                return null;
            }

            var file = Path.Combine(cache, name);
            if (new FileInfo(file) is not { Exists: true } there || there.Length != inside.Length)
            {
                Directory.CreateDirectory(cache);
                using (var target = File.Create(file + ".tmp"))
                {
                    inside.CopyTo(target);
                }

                File.Move(file + ".tmp", file, overwrite: true);
            }

            return file;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log($"Couldn't unpack {name}: {exception.Message}");
            return null;
        }
    }
}
