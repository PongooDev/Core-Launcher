namespace Core.Launcher.Hosting.Logging;

/// <summary>
/// One log the UI shows as a tab (Launcher, Backend, Client, Server 1, ...), optionally mirrored to a file. The tab
/// keeps only the last <see cref="MaxLines"/> lines; <see cref="ReadAll"/> gives the complete log for copying.
/// </summary>
public sealed class LogChannel : IDisposable
{
    private const int MaxLines = 5000;

    private readonly Lock _gate = new();
    private readonly Queue<string> _lines = new();
    private readonly StreamWriter? _file;
    private readonly string? _filePath;
    private IReadOnlyList<LogSource> _sources = [];
    private readonly bool _timestamp;
    private bool _fileFailed;

    public LogChannel(string name, string? filePath = null, bool timestamp = false)
    {
        Name = name;
        _timestamp = timestamp;
        if (filePath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            RotatePrevious(filePath);
            _filePath = filePath;
            _file = new StreamWriter(new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
        }
    }

    /// <summary>A log mirrored to <paramref name="mirror"/> (tests).</summary>
    internal LogChannel(string name, Stream mirror)
    {
        Name = name;
        _file = new StreamWriter(mirror) { AutoFlush = true };
    }

    public string Name { get; }

    public event Action<LogChannel, string>? LineWritten;

    public void Write(string message)
    {
        foreach (var part in message.Replace("\r\n", "\n").Split('\n'))
        {
            var line = _timestamp ? $"[{DateTime.Now:HH:mm:ss.fff}] {part}" : part;
            string? failure;
            lock (_gate)
            {
                Keep(line);
                failure = WriteToFile(line);
                if (failure is not null)
                {
                    Keep(failure);
                }
            }

            LineWritten?.Invoke(this, line);
            if (failure is not null)
            {
                LineWritten?.Invoke(this, failure);
            }
        }
    }

    private void Keep(string line)
    {
        _lines.Enqueue(line);
        if (_lines.Count > MaxLines)
        {
            _lines.Dequeue();
        }
    }

    /// <summary>
    /// Mirrors the line to the file. Never throws: the server pool's timer and the backend's output write here from
    /// background threads, where an exception (a full disk) ended the launcher and every server with it. Returns the
    /// line that says so, the first time.
    /// </summary>
    private string? WriteToFile(string line)
    {
        try
        {
            _file?.WriteLine(line);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            if (_fileFailed || exception is ObjectDisposedException)
            {
                return null;
            }

            _fileFailed = true;
            return $"(launcher) This log's file can't be written ({exception.Message.TrimEnd('.')}): lines may be missing from it";
        }
    }

    /// <summary>
    /// The Core DLL logs of the process this tab follows now (or followed last), which hold all of its lines: a server
    /// writes far more than <see cref="MaxLines"/> in a match, and reporters attached the tab's last 5,000 lines.
    /// </summary>
    public IReadOnlyList<LogSource> Sources
    {
        get
        {
            lock (_gate)
            {
                return _sources;
            }
        }

        set
        {
            lock (_gate)
            {
                _sources = value;
            }
        }
    }

    /// <summary>Sets <see cref="Sources"/> to <paramref name="replacement"/> only while they are still <paramref name="expected"/>.</summary>
    public void ReplaceSources(IReadOnlyList<LogSource> expected, IReadOnlyList<LogSource> replacement)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_sources, expected))
            {
                _sources = replacement;
            }
        }
    }

    /// <summary>
    /// The complete log: every line of the <see cref="Sources"/> when there are any, the mirror file's when there is one
    /// (all of this launcher run), otherwise the lines the tab holds.
    /// </summary>
    public IReadOnlyList<string> ReadAll()
    {
        if (Sources is { Count: > 0 } sources && CoreLogFiles.ReadMerged(sources) is { } merged)
        {
            return merged;
        }

        if (_filePath is not null && CoreLogFiles.ReadShared(_filePath) is { } text)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n');
            return lines.Length > 0 && lines[^1].Length == 0 ? lines[..^1] : lines;
        }

        return Snapshot();
    }

    public IReadOnlyList<string> Snapshot()
    {
        lock (_gate)
        {
            return [.. _lines];
        }
    }

    private static void RotatePrevious(string filePath)
    {
        if (!File.Exists(filePath))
        {
            return;
        }

        try
        {
            File.Move(filePath, Path.ChangeExtension(filePath, ".previous" + Path.GetExtension(filePath)), true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            try
            {
                _file?.Dispose();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Its last lines don't fit on a full disk.
            }
        }
    }
}
