using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Core.Launcher.Hosting.Logging;

/// <summary>One log of the zip: its name there and the file it comes from.</summary>
/// <param name="GameLog">CoreClient's or CoreRedirect's: only the kinds of lines <see cref="LogBundle.KeepsGameLine"/> knows go in.</param>
/// <param name="EngineLog">The engine's own (<see cref="Logging.EngineLog"/>): only what <see cref="LogBundle.EngineLines"/> lets through goes in.</param>
public sealed record BundledLog(string Name, string FilePath, bool GameLog, bool EngineLog = false);

/// <param name="Path">The zip.</param>
/// <param name="Logs">The logs in it.</param>
public sealed record LogBundleResult(string Path, IReadOnlyList<string> Logs);

/// <summary>
/// The zip of a bug report: the newest logs that matter, cleaned by <see cref="LogRedactor"/>. It is written to a folder on
/// this PC and goes nowhere by itself.
/// </summary>
public static partial class LogBundle
{
    /// <summary>A long match's log keeps its start (what was found on this build) and its end (what went wrong).</summary>
    internal const int KeptStart = 1_000_000;

    internal const int KeptEnd = 6_000_000;

    /// <summary>
    /// The logs to send: the launcher's and the backend's with the ones of the run before, and the newest of the server and
    /// client, those of the part <paramref name="first"/> at the top, with the last crash's own logs (<paramref name="crash"/>'s,
    /// or the newest there is). A running game's log is still next to its exe; the launcher moves it to <paramref name="coreLogs"/> when it exits.
    /// </summary>
    public static IReadOnlyList<BundledLog> Pick(string logs, string coreLogs, IEnumerable<string> buildDirectories, ReportAbout first = ReportAbout.Launcher, IReadOnlyList<string>? crash = null)
    {
        var picked = new List<BundledLog>();
        foreach (var path in (crash ?? []).Where(File.Exists))
        {
            Take(new FileInfo(path));
        }

        foreach (var name in new[] { "Launcher.log", "Launcher.previous.log", "Backend.log", "Backend.previous.log" })
        {
            if (File.Exists(Path.Combine(logs, name)))
            {
                picked.Add(new BundledLog(name, Path.Combine(logs, name), false));
            }
        }

        var core = new[] { coreLogs }.Concat(buildDirectories).Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(Files)
            .OrderByDescending(file => file.LastWriteTimeUtc).ToList();
        if (crash is null && core.FirstOrDefault(file => file.Name.StartsWith(EngineLog.Prefix, StringComparison.OrdinalIgnoreCase)) is { } crashed)
        {
            var process = crashed.Name[EngineLog.Prefix.Length..];
            foreach (var file in core.Where(file => file.Name.EndsWith("_log_" + process, StringComparison.OrdinalIgnoreCase)))
            {
                Take(file);
            }
        }

        // A server and a client each have a redirect log of their own, named after the same process.
        foreach (var (prefix, count) in new[] { ("Server_log_", 2), ("Client_log_", 1) })
        {
            foreach (var file in core.Where(file => file.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Take(count))
            {
                Take(file);
                if (core.FirstOrDefault(other => other.Name.Equals("Redirect_log_" + file.Name[prefix.Length..], StringComparison.OrdinalIgnoreCase)) is { } redirect)
                {
                    Take(redirect);
                }
            }
        }

        return first switch
        {
            ReportAbout.Game => [.. picked.OrderBy(log => log.Name.Contains("_log_", StringComparison.OrdinalIgnoreCase) ? 0 : 1)],
            ReportAbout.Backend => [.. picked.OrderBy(log => log.Name.StartsWith("Backend.", StringComparison.OrdinalIgnoreCase) ? 0 : 1)],
            _ => picked,
        };

        void Take(FileInfo file)
        {
            if (picked.All(log => log.Name != file.Name))
            {
                picked.Add(new BundledLog(file.Name, file.FullName, !file.Name.StartsWith("Server_", StringComparison.OrdinalIgnoreCase),
                    file.Name.StartsWith(EngineLog.Prefix, StringComparison.OrdinalIgnoreCase)));
            }
        }
    }

    private static IEnumerable<FileInfo> Files(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? new DirectoryInfo(folder).GetFiles("*_log_*.txt") : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Writes the zip into <paramref name="folder"/>. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when it can't.</summary>
    /// <param name="about">What the launcher is running on (Copy diagnostics' text), put in as about.txt.</param>
    public static LogBundleResult Write(IReadOnlyList<BundledLog> logs, LogRedactor redactor, string about, string folder, DateTime now, CancellationToken cancellation = default)
    {
        var read = logs.Select(log => (log.Name, log.GameLog, log.EngineLog, Lines: ReadLines(log.FilePath))).Where(log => log.Lines is not null).ToList();
        foreach (var (_, _, _, lines) in read)
        {
            redactor.Learn(lines!);
        }

        Directory.CreateDirectory(folder);
        var path = Free(Path.Combine(folder, $"Core-logs-{now.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture)}.zip"));
        var unfinished = path + ".tmp";
        try
        {
            using (var zip = new ZipArchive(File.Create(unfinished), ZipArchiveMode.Create))
            {
                Add(zip, "about.txt", about.ReplaceLineEndings("\n").Split('\n').Select(redactor.Clean));
                foreach (var (name, gameLog, engineLog, lines) in read)
                {
                    cancellation.ThrowIfCancellationRequested();
                    Add(zip, name, engineLog ? EngineLines(lines!, redactor, cancellation) : Cleaned(lines!, gameLog, redactor, cancellation));
                }
            }

            File.Move(unfinished, path);
        }
        catch
        {
            File.Delete(unfinished);
            throw;
        }

        return new LogBundleResult(path, [.. read.Select(log => log.Name)]);
    }

    internal static IEnumerable<string> Cleaned(IEnumerable<string> lines, bool gameLog, LogRedactor redactor, CancellationToken cancellation = default)
    {
        var left = 0;
        foreach (var line in lines)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!gameLog)
            {
                yield return redactor.Clean(line);
            }
            else if (KeepsGameLine(line))
            {
                yield return redactor.Clean(WithoutQueries(line));
            }
            else if (line.Trim().Length > 0)
            {
                ++left;
            }
        }

        if (left > 0)
        {
            yield return $"[{left} lines of other kinds were left out]";
        }
    }

    /// <summary>
    /// The game's own process writes these logs, and what a new build or DLL puts in them isn't known here, so it is the other
    /// way round than for the rest: only known kinds of lines go in.
    /// </summary>
    internal static bool KeepsGameLine(string line) => KnownLine().IsMatch(line.TrimStart('\uFEFF')) || StackLine().IsMatch(line);

    /// <summary>What a request asked for is enough; its parameters hold sessions and ids.</summary>
    internal static string WithoutQueries(string line) => Query().Replace(line, "$1");

    /// <summary>
    /// The engine's log: its command line, travel addresses and online parts hold logins and tokens, so only the parts that
    /// explain a crash go in, and everything of a fatal error, whose message may run over several lines.
    /// </summary>
    internal static IEnumerable<string> EngineLines(IEnumerable<string> lines, LogRedactor redactor, CancellationToken cancellation = default)
    {
        var left = 0;
        var fatal = false;
        foreach (var line in lines)
        {
            cancellation.ThrowIfCancellationRequested();
            var category = EngineCategory().Match(line);
            if (category.Success)
            {
                fatal = FatalLine().IsMatch(line);
            }

            if (fatal || category.Success && KeptCategory().IsMatch(category.Groups[1].Value) && !AboutPlayer().IsMatch(line) || LogOpened().IsMatch(line))
            {
                yield return redactor.Clean(TravelOptions().Replace(line, ""));
            }
            else if (line.Trim().Length > 0)
            {
                ++left;
            }
        }

        if (left > 0)
        {
            yield return $"[{left} lines of other kinds were left out]";
        }
    }

    private static List<string>? ReadLines(string path)
    {
        if (CoreLogFiles.ReadShared(path) is not { } text)
        {
            return null;
        }

        if (text.Length > KeptStart + KeptEnd)
        {
            // Whole lines only, so that no address or token is cut in two and missed.
            var start = text.LastIndexOf('\n', KeptStart);
            var end = text.IndexOf('\n', text.Length - KeptEnd);
            text = $"{text[..Math.Max(start, 0)]}\n[{(end - start) / 1_000_000d:0.0} MB in the middle were left out]\n{(end < 0 ? "" : text[(end + 1)..])}";
        }

        return [.. text.Split('\n').Select(line => line.TrimEnd('\r'))];
    }

    private static void Add(ZipArchive zip, string name, IEnumerable<string> lines)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
        foreach (var line in lines)
        {
            writer.WriteLine(line);
        }
    }

    private static string Free(string path)
    {
        var free = path;
        for (var number = 2; File.Exists(free); ++number)
        {
            free = Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)}-{number}.zip");
        }

        return free;
    }

    // CoreV2's Log.cpp: "[HH:mm:ss.fff] [Info] Finder: ...". Epic's categories that talk to a backend are not among them.
    [GeneratedRegex(@"^\[[\d:.]+\] \[(?:Info|Warning|Error|Debug|Trace)\] (?:Core (?:Client|Redirect|Server) |Finder: |Hook |Object layout: |Packed exe|Pak signing: |Purchase config: |Redirect: |Voice chat: |GameThread: |Diagnostics: |Cheats: |Edit on Release|Reset on Release|Exception 0x|Crash|Log(?:Fort|Athena|Creative)(?!\w*(?:Online|Http|Mcp|Account|Party|Chat|Web|Social))\w*: )", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex KnownLine();

    [GeneratedRegex(@"^\s+(?:#\d+|\[rsp\+[0-9A-Fa-f]+\])\s+[\w.\-]+\+0x[0-9A-Fa-f]+", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex StackLine();

    // "[2026.12.30-12.37.13:434][306]LogWindows: Error: ...", the part in brackets missing at the start of a log.
    [GeneratedRegex(@"^\uFEFF?(?:\[[\d.:\-]+\]\[[\d ]+\])?([A-Za-z]\w+): ", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex EngineCategory();

    [GeneratedRegex(@"^Log(?:Init|Exit|Windows|Core|HAL|Memory|Garbage|PakFile|IoDispatcher|IoStore|FileManager|PlatformFile|Streaming|StreamableManager|AssetRegistry|AsyncLoading\w*|Load|LoadingDev|Level|World|LevelStreaming\w*|Linker|Serialization|Package\w*|UObject\w*|Class|Script\w*|RHI|D3D1[12]RHI|DXGI|Renderer|RenderCore|Shader\w*|Texture\w*|Physics\w*|Chaos\w*|Navigation|Audio\w*|XAudio2|ModuleManager|TaskGraph|ThreadingWindows|Threading|Blueprint\w*|Property\w*)$", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex KeptCategory();

    [GeneratedRegex(@"\b(?:Command ?Line|Computer|User(?:name)?|Login(?: ?Id)?|Account|Machine(?: ?Id)?|Device ?Id|AUTH_\w+|epicusername|epicuserid)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex AboutPlayer();

    // LogExit and the log's own last line follow without being part of it, as they are of kinds that stay anyway.
    [GeneratedRegex(@": (?:Fatal: |Error: (?:=== Critical error|Hang detected on))|Fatal error", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex FatalLine();

    [GeneratedRegex(@"^\uFEFF?(?:\[[\d.:\-]+\]\[[\d ]+\])?Log file (?:open|closed), ", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex LogOpened();

    // "LoadMap: 1.2.3.4/Game/Maps/Frontend?Name=...?EncryptionToken=...", which has no "https://" in front.
    [GeneratedRegex(@"\?(?=\w+(?:=|\?|$|\s)).*", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex TravelOptions();

    [GeneratedRegex(@"(\w+://[^\s?]+)\?\S*", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Query();
}
