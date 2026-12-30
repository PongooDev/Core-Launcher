using System.Text.Json;

namespace Core.Launcher.Hosting.Components;

/// <summary>
/// The SHA-256 of big installed files, remembered with the path, size and times they had (hashes.json), so that a pak of
/// 1 GB isn't read again at every start. A file that differs in any of them is hashed again.
/// </summary>
public sealed class KnownHashes(string path)
{
    /// <summary>After this long Windows has written a file to the disk, also one that can't be flushed (a game has it open).</summary>
    private static readonly TimeSpan Settled = TimeSpan.FromMinutes(10);

    private readonly Lock _gate = new();

    /// <summary>The file's SHA-256 in lower-case hex, from memory when it is still the file that was hashed.</summary>
    public async Task<string> Sha256Async(string file, CancellationToken cancellation)
    {
        file = Path.GetFullPath(file);
        var now = Known.Of(file, "");
        lock (_gate)
        {
            if (Read().FirstOrDefault(known => Same(known.Path, file)) is { } known && known with { Sha256 = "", Path = file } == now)
            {
                return known.Sha256;
            }
        }

        var hash = await Downloads.Sha256Async(file, cancellation);
        if (Known.Of(file, "") == now && IsOnDisk(file))
        {
            Change(known => [.. known.Where(other => !Same(other.Path, file)), now with { Sha256 = hash }]);
        }

        return hash;
    }

    /// <summary>Forgets the files in <paramref name="folder"/>: the next check reads them again.</summary>
    public void Forget(string folder)
    {
        folder = Path.GetFullPath(folder);
        Change(known => [.. known.Where(other => !Same(Path.GetDirectoryName(other.Path)!, folder))]);
    }

    // A bluescreen soon after a file was written can leave it with its size and times but full of zeroes: what is remembered
    // has to be on the disk, not only in Windows' cache.
    private static bool IsOnDisk(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            stream.Flush(flushToDisk: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > Settled && DateTime.UtcNow - File.GetCreationTimeUtc(file) > Settled;
        }
    }

    private void Change(Func<List<Known>, List<Known>> change)
    {
        lock (_gate)
        {
            try
            {
                var known = Read();
                var changed = change(known);
                if (changed.SequenceEqual(known))
                {
                    return;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(changed));
                File.Move(path + ".tmp", path, true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Only the time saved next time is lost.
            }
        }
    }

    private List<Known> Read()
    {
        try
        {
            return JsonSerializer.Deserialize<List<Known>>(File.ReadAllText(path))?.Where(known => known is { Path.Length: > 0, Sha256.Length: 64 }).ToList() ?? [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private sealed record Known(string Path, long Size, long Written, long Created, string Sha256)
    {
        public static Known Of(string file, string sha256)
        {
            var info = new FileInfo(file);
            return new Known(file, info.Length, info.LastWriteTimeUtc.Ticks, info.CreationTimeUtc.Ticks, sha256);
        }
    }
}
