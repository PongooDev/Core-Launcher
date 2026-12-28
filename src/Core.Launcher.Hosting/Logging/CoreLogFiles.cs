using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Core.Launcher.Hosting.Logging;

/// <summary>One of the Core DLL logs behind a log tab, with the prefix its lines get there ("[Server] ").</summary>
public sealed record LogSource(string Prefix, string FilePath);

/// <summary>
/// The Core DLLs' own logs (<c>Server_log_&lt;pid&gt;.txt</c> and the like): CoreV2 writes them, complete, next to the
/// game's exe while it runs, and the launcher moves them into Logs\Core once the process has exited.
/// </summary>
public static partial class CoreLogFiles
{
    /// <summary>The newest logs that are always kept, whatever their age or size.</summary>
    public const int KeptAlways = 100;

    /// <summary>Older logs are kept while younger than this and within <see cref="KeptBytes"/>.</summary>
    public static readonly TimeSpan KeptAge = TimeSpan.FromDays(7);

    public const long KeptBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>A log written to this recently may still belong to a process that is starting or exiting.</summary>
    private static readonly TimeSpan OrphanQuietTime = TimeSpan.FromMinutes(1);

    [GeneratedRegex(@"^(?:Server|Client|Redirect)_log_(?<pid>\d+)\.txt$", RegexOptions.IgnoreCase)]
    private static partial Regex LogName();

    [GeneratedRegex(@"^\[(?<h>\d{2}):(?<m>\d{2}):(?<s>\d{2})\.(?<ms>\d{3})\]")]
    private static partial Regex Timestamp();

    /// <summary>
    /// Where Core.dll and CoreRedirect.dll put a log they can't open beside the exe (CoreV2 Log::InitializeOrFallBack). Always
    /// the default folder, whichever data folder this launcher uses: Core doesn't know that one.
    /// </summary>
    public static string FallbackFolder => LauncherPaths.Default.CoreLogs;

    /// <summary>
    /// <paramref name="name"/> in <paramref name="folder"/> when a process started at <paramref name="startedUtc"/> writes it
    /// there, or null. An older log of that name is another process's: Windows reuses process ids.
    /// </summary>
    public static string? Fallback(string folder, string name, DateTime startedUtc)
    {
        // The process starts a moment before the launcher takes the time.
        var file = new FileInfo(Path.Combine(folder, name));
        return file.Exists && file.LastWriteTimeUtc >= startedUtc - TimeSpan.FromSeconds(1) ? file.FullName : null;
    }

    /// <summary>
    /// What to say when Core is loaded in the game but its log isn't there, though <see cref="WriteProblem"/> found nothing.
    /// Why isn't known: in CoreV2 #1252 neither DLL's log came at any start, until the PC was restarted.
    /// </summary>
    public static string NotWritten(string buildDirectory) =>
        $@"The server started, but Core hasn't written its log in {buildDirectory}, so the launcher can't see when it is ready. Restart the PC. If that doesn't help, look in your antivirus' history for something it blocked, then try the build in a folder outside Documents and OneDrive, such as C:\Games";

    /// <summary>
    /// Why a Core DLL can't write its log into <paramref name="buildDirectory"/>, or null when it can. Core goes on without
    /// a log then, and the launcher, which waits for the server's "Server ready" line in it, stopped and restarted a server
    /// that was fine for as long as it ran. Tries it with a file named like a log, gone again as it is closed.
    /// </summary>
    public static string? WriteProblem(string buildDirectory)
    {
        try
        {
            using var file = new FileStream(Path.Combine(buildDirectory, $"Server_log_{Environment.ProcessId}.txt"), FileMode.Create, FileAccess.Write,
                FileShare.None, 4096, FileOptions.DeleteOnClose);
            file.WriteByte((byte)'\n');
            file.Flush(flushToDisk: true);
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return $"Windows doesn't let Core write its log into {buildDirectory}, and a server can't run without it. Move the build to a folder of your own (not Documents, Desktop, OneDrive or Program Files), or allow it in your antivirus or Controlled folder access";
        }
        catch (IOException exception) when (Explain.IsDiskFull(exception))
        {
            return $"The drive the build is on ({Path.GetPathRoot(buildDirectory)}) is full, and a server can't run without writing its log there. Free some space on it";
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Moves <paramref name="filePath"/> into <paramref name="folder"/> under its own name. Windows reuses process ids, so
    /// an older log there with the same name is kept, renamed after its last write, instead of being overwritten.
    /// </summary>
    public static string Collect(string filePath, string folder)
    {
        Directory.CreateDirectory(folder);
        var destination = Path.Combine(folder, Path.GetFileName(filePath));
        if (string.Equals(Path.GetFullPath(filePath), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
        {
            return destination;
        }

        if (File.Exists(destination))
        {
            var stamp = File.GetLastWriteTime(destination).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var kept = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(destination)}.{stamp}{Path.GetExtension(destination)}");
            File.Move(destination, kept, true);
        }

        File.Move(filePath, destination);
        return destination;
    }

    /// <summary>
    /// Deletes the oldest logs in <paramref name="folder"/>: the newest <see cref="KeptAlways"/> stay, and older ones
    /// stay while younger than <see cref="KeptAge"/> and within <see cref="KeptBytes"/> in all. A server restarted after
    /// every match writes two logs a match (Server and Redirect), so a count alone dropped a day's matches.
    /// </summary>
    public static void Prune(string folder, DateTime utcNow)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        long bytes = 0;
        var index = 0;
        foreach (var file in new DirectoryInfo(folder).GetFiles().OrderByDescending(file => file.LastWriteTimeUtc))
        {
            bytes += file.Length;
            if (index++ < KeptAlways || (utcNow - file.LastWriteTimeUtc < KeptAge && bytes <= KeptBytes))
            {
                continue;
            }

            try
            {
                file.Delete();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// Moves the Core logs left next to a build's exe into <paramref name="folder"/>: the launcher moves a log when its
    /// process exits, so a launcher that was closed by Windows, killed or crashed while a game ran left them there
    /// (Core-Launcher #31). Logs of running processes, and logs written to in the last minute, stay.
    /// </summary>
    public static int CollectOrphans(string buildDirectory, string folder, DateTime utcNow, Func<int, bool>? isRunning = null)
    {
        if (!Directory.Exists(buildDirectory))
        {
            return 0;
        }

        isRunning ??= IsRunning;
        var moved = 0;
        foreach (var file in new DirectoryInfo(buildDirectory).GetFiles("*_log_*.txt"))
        {
            if (LogName().Match(file.Name) is not { Success: true } match ||
                !int.TryParse(match.Groups["pid"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) ||
                utcNow - file.LastWriteTimeUtc < OrphanQuietTime ||
                isRunning(pid))
            {
                continue;
            }

            try
            {
                Collect(file.FullName, folder);
                moved++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        return moved;
    }

    /// <summary>
    /// Every line of <paramref name="sources"/>, prefixed, merged in the order their timestamps give ("[HH:mm:ss.fff]",
    /// as CoreV2 writes them; a line without one stays after the line before it). Null when none could be read.
    /// </summary>
    public static IReadOnlyList<string>? ReadMerged(IReadOnlyList<LogSource> sources)
    {
        var streams = new List<List<(TimeSpan Time, string Line)>>();
        foreach (var source in sources)
        {
            if (ReadShared(source.FilePath) is not { } text)
            {
                continue;
            }

            var lines = new List<(TimeSpan, string)>();
            var time = TimeSpan.Zero;
            var day = TimeSpan.Zero;
            foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.Length == 0)
                {
                    continue;
                }

                if (Timestamp().Match(line) is { Success: true } stamp)
                {
                    var next = day + new TimeSpan(0, Number(stamp, "h"), Number(stamp, "m"), Number(stamp, "s"), Number(stamp, "ms"));
                    if (next < time - TimeSpan.FromHours(12))
                    {
                        day += TimeSpan.FromDays(1);
                        next += TimeSpan.FromDays(1);
                    }

                    time = next;
                }

                lines.Add((time, source.Prefix + line));
            }

            streams.Add(lines);
        }

        if (streams.Count == 0)
        {
            return null;
        }

        var merged = new List<string>(streams.Sum(stream => stream.Count));
        var positions = new int[streams.Count];
        while (true)
        {
            var best = -1;
            for (var index = 0; index < streams.Count; ++index)
            {
                if (positions[index] < streams[index].Count &&
                    (best < 0 || streams[index][positions[index]].Time < streams[best][positions[best]].Time))
                {
                    best = index;
                }
            }

            if (best < 0)
            {
                return merged;
            }

            merged.Add(streams[best][positions[best]++].Line);
        }
    }

    /// <summary>The whole file, read while its writer may still have it open (CoreV2 allows readers). Null when it can't be read.</summary>
    public static string? ReadShared(string filePath)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int Number(Match match, string group) => int.Parse(match.Groups[group].ValueSpan, CultureInfo.InvariantCulture);

    private static bool IsRunning(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Running, but in another session or elevated: leave its log alone.
            return true;
        }
    }
}
