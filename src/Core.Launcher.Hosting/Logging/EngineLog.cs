using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Core.Launcher.Hosting.Processes;

namespace Core.Launcher.Hosting.Logging;

/// <param name="Fatal">It ends with a fatal error.</param>
/// <param name="Hang">It ends with the engine giving up on a thread that stood still. The exit code is 0 then.</param>
public sealed record EngineLogEnd(bool Fatal, bool Hang, CrashCause Cause);

/// <summary>
/// The engine's own log (FortniteGame.log). It says why the game crashed, and the game's next start renames it, so the
/// launcher keeps a crash's beside the Core logs, as Game_log_&lt;pid&gt;.txt.
/// </summary>
public static partial class EngineLog
{
    public const string Prefix = "Game_log_";

    /// <summary>How many crashes' logs are kept.</summary>
    internal const int Kept = 6;

    /// <summary>A crash is at the end; a day's log needn't be copied whole.</summary>
    private const long KeptBytes = 32L * 1024 * 1024;

    private const int EndBytes = 64 * 1024;

    /// <summary>A process opens its log this long after its start at most: a packed exe on a busy PC takes minutes.</summary>
    private static readonly TimeSpan OpensWithin = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The log in <paramref name="folder"/> of a process that ran from <paramref name="started"/> to <paramref name="exited"/>
    /// (UTC), or null. Several servers write there at once (FortniteGame_2.log and so on), and the log doesn't name its
    /// process: it is the one nobody writes any more, opened after the start and written last nearest the exit.
    /// </summary>
    public static string? Find(string folder, DateTime started, DateTime exited)
    {
        try
        {
            return !Directory.Exists(folder) ? null : new DirectoryInfo(folder).GetFiles("FortniteGame*.log")
                .Where(file => !file.Name.Contains("-backup-", StringComparison.OrdinalIgnoreCase) && file.LastWriteTimeUtc >= started)
                .OrderBy(file => (file.LastWriteTimeUtc - exited).Duration())
                .FirstOrDefault(file => IsLetGo(file.FullName) && Opened(file.FullName) is { } opened
                    && opened >= started - TimeSpan.FromSeconds(2) && opened <= started + OpensWithin && opened <= exited + TimeSpan.FromSeconds(2))?.FullName;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What the last lines say. Null when the log can't be read.</summary>
    public static EngineLogEnd? ReadEnd(string path)
    {
        try
        {
            using var stream = Open(path);
            stream.Position = Math.Max(0, stream.Length - EndBytes);
            using var reader = new StreamReader(stream, new UTF8Encoding(false));
            return Judge(reader.ReadToEnd());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static EngineLogEnd Judge(string end)
    {
        var hang = end.Contains("Hang detected on ", StringComparison.Ordinal);
        var fatal = end.Contains("=== Critical error: ===", StringComparison.Ordinal) || end.Contains("Fatal error!", StringComparison.Ordinal);
        if (!hang && !fatal)
        {
            return new(false, false, CrashCause.Unknown);
        }

        // Video memory before memory: its message has both words.
        return new(fatal, hang,
            VideoMemory().IsMatch(end) ? CrashCause.VideoMemory
            : Memory().IsMatch(end) ? CrashCause.Memory
            : Graphics().IsMatch(end) ? CrashCause.Graphics
            : Files().IsMatch(end) ? CrashCause.Files
            : CrashCause.Unknown);
    }

    /// <summary>Copies <paramref name="path"/> into <paramref name="folder"/> for process <paramref name="processId"/>. Null when it can't.</summary>
    public static string? Keep(string path, string folder, int processId)
    {
        var destination = Path.Combine(folder, $"{Prefix}{processId}.txt");
        try
        {
            Directory.CreateDirectory(folder);
            using (var from = Open(path))
            using (var to = new FileStream(destination, FileMode.Create, FileAccess.Write))
            {
                if (from.Length > KeptBytes)
                {
                    from.Position = from.Length - KeptBytes;
                    while (from.ReadByte() is not ('\n' or -1))
                    {
                    }
                }

                from.CopyTo(to);
            }

            foreach (var old in new DirectoryInfo(folder).GetFiles(Prefix + "*.txt").OrderByDescending(file => file.LastWriteTimeUtc).Skip(Kept))
            {
                old.Delete();
            }

            return destination;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return File.Exists(destination) ? destination : null;
        }
    }

    // Lets the next start rename the log while it is read here.
    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static bool IsLetGo(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>When its first line says it was opened ("Log file open, 12/31/26 10:58:01", local time), as UTC.</summary>
    private static DateTime? Opened(string path)
    {
        using var reader = new StreamReader(Open(path), new UTF8Encoding(false));
        return FirstLine().Match(reader.ReadLine() ?? "") is { Success: true } match
            && DateTime.TryParseExact(match.Groups[1].Value, "MM/dd/yy HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal, out var opened)
            ? opened : null;
    }

    [GeneratedRegex(@"Log file open, (\d\d/\d\d/\d\d \d\d:\d\d:\d\d)")]
    private static partial Regex FirstLine();

    [GeneratedRegex(@"Out of video memory|E_OUTOFMEMORY", RegexOptions.IgnoreCase)]
    private static partial Regex VideoMemory();

    [GeneratedRegex(@"Ran out of memory|Out of memory|OutOfMemory|0xC0000017|0xC000012D", RegexOptions.IgnoreCase)]
    private static partial Regex Memory();

    [GeneratedRegex(@"DXGI_ERROR_|D3D device being lost|GPU (?:has )?(?:crash|hung)|0x887A00(?:05|06|07|20)", RegexOptions.IgnoreCase)]
    private static partial Regex Graphics();

    [GeneratedRegex(@"Corrupt data found|I/O (?:error|failure)|failed (?:to )?read(?:ing)? (?:from )?.*\.(?:pak|ucas|utoc)|Pak chunk signing mismatch|EXCEPTION_IN_PAGE_ERROR|0xC0000006", RegexOptions.IgnoreCase)]
    private static partial Regex Files();
}
