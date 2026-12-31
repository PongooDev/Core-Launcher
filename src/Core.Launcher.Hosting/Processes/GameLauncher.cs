using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Native;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Processes;

public sealed record GameStart(string Label, BuildSettings Build, IReadOnlyList<DllRole> Dlls, string Arguments, bool Minimized, LogChannel Output, bool Decrypt = false);

/// <summary>Starts the build's exe with its Core DLLs and follows the DLLs' logs.</summary>
public sealed class GameLauncher
{
    private readonly JobObject _job;
    private readonly DllStore _dlls;
    private readonly LauncherPaths _paths;
    private readonly LogChannel _log;
    private readonly BuildDecryptor _decryptor;
    private readonly HashSet<string> _checkedExecutables = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _sweptDirectories = new(StringComparer.OrdinalIgnoreCase);

    public GameLauncher(JobObject job, DllStore dlls, LauncherPaths paths, LogChannel log, BuildDecryptor decryptor)
    {
        _job = job;
        _dlls = dlls;
        _paths = paths;
        _log = log;
        _decryptor = decryptor;
    }

    /// <summary>Throws <see cref="DllException"/> or <see cref="InvalidOperationException"/> with a message for the user when the game can't start.</summary>
    public RunningGame Start(GameStart start)
    {
        var executable = start.Build.ExecutablePath;
        if (PeImage.CheckX64(executable, dll: false) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        // Un-pack the exe (Arxan, builds 1.9.1+) before anything reads or patches it: the command-line whitelist the
        // server patch looks for is encrypted until this runs, and Core's patches would be overwritten by the packer's
        // stub at the entry point otherwise. Opt-in (Settings.DecryptPackedBuilds); when off, the build's packed
        // original is put back. Never fails the launch (see BuildDecryptor).
        _decryptor.Decrypt(executable, start.Build.Name, start.Decrypt);

        if (start.Dlls.Contains(DllRole.Server))
        {
            if (CoreLogFiles.WriteProblem(Path.GetDirectoryName(executable)!) is { } unwritable)
            {
                throw new InvalidOperationException(unwritable);
            }

            PatchWhitelist(executable);
        }

        CollectOrphanedLogs(Path.GetDirectoryName(executable)!);
        var dlls = _dlls.Resolve(start.Dlls);
        _log.Write($"{start.Label}: starting {executable} {System.Text.RegularExpressions.Regex.Replace(start.Arguments, @"-AUTH_PASSWORD=(?:""[^""]*""|\S+)", "-AUTH_PASSWORD=***")}");
        foreach (var dll in dlls)
        {
            _log.Write($"{start.Label}: loading {dll.Path}");
        }

        var server = start.Dlls.Contains(DllRole.Server);
        var process = GameProcess.Start(new GameLaunch(executable, start.Arguments, [.. dlls.Select(dll => dll.Path)], start.Minimized, FullSpeedInBackground: server), _job);
        _log.Write($"{start.Label}: pid {process.Id}, {dlls.Count} DLL(s) queued, resumed");
        if (process.FullSpeedInBackground == false)
        {
            _log.Write($"{start.Label}: Windows refused the power throttling opt-out; the server may slow down while its windows are minimized");
        }

        return new RunningGame(start, process, dlls, _paths, _log);
    }

    /// <summary>Once per build folder a session, before its first game starts: <see cref="CoreLogFiles.CollectOrphans"/>.</summary>
    private void CollectOrphanedLogs(string directory)
    {
        if (!_sweptDirectories.Add(directory))
        {
            return;
        }

        var moved = CoreLogFiles.CollectOrphans(directory, _paths.CoreLogs, DateTime.UtcNow);
        if (moved > 0)
        {
            _log.Write($"Moved {moved} Core log(s) left in {directory} by games that ran without the launcher following them into {_paths.CoreLogs}");
            CoreLogFiles.Prune(_paths.CoreLogs, DateTime.UtcNow);
        }
    }

    /// <summary>Once per exe a session: lets -nullrhi through its command line whitelist (<see cref="ExePatcher"/>).</summary>
    private void PatchWhitelist(string executable)
    {
        if (!_checkedExecutables.Add(executable))
        {
            return;
        }

        try
        {
            if (ExePatcher.PatchWhitelist(executable) == ExePatcher.Result.Patched)
            {
                _log.Write($"Patched {executable}: its command line whitelist now lets -nullrhi, -nosplash, -nosound and -log through");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Core's server makes the same change in memory, so the server still starts.
            _log.Write($"Couldn't patch {executable} ({exception.Message}); Core lets -nullrhi through in memory instead");
        }
    }
}

public sealed class RunningGame : IServerInstance
{
    public const string ReadyLine = "Server ready";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Once "Server ready" is seen nothing waits on a log line any more, so the logs are read once a second: the lines
    /// only feed the Logs page, and the launcher takes less of the PC the match runs on.
    /// </summary>
    private static readonly TimeSpan ReadyPollInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long the queued DLLs may take to load before the log calls them missing. A packed exe's own start-up runs
    /// before the queued LoadLibrary calls: about 40 s of CPU on 13.20, more on a PC already running a game. It is as
    /// long as the default ready timeout.
    /// </summary>
    internal static readonly TimeSpan ModuleTimeout = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long a loaded Core.dll's log may take to appear. Core opens it while the DLL loads (CoreV2 Server\Boot.cpp,
    /// Boot::Initialize), before it waits for the packer, and tries only once.
    /// </summary>
    internal static readonly TimeSpan LogTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan ConsoleTimeout = TimeSpan.FromMinutes(3);

    private readonly GameStart _start;
    private readonly List<(DllRole Role, string Path)> _dlls;
    private readonly LauncherPaths _paths;
    private readonly LogChannel _log;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _stop = new();
    private readonly PowerRequest? _awake;
    private readonly Func<long> _milliseconds;
    private readonly string _fallbackLogs;
    private IReadOnlyList<LogSource> _sources = [];
    private long _coreLoadedAt;
    private long _logLines;
    private volatile string? _logProblem;
    private volatile bool _stopped;

    internal RunningGame(GameStart start, GameProcess process, List<(DllRole Role, string Path)> dlls, LauncherPaths paths, LogChannel log,
        Func<long>? milliseconds = null, string? fallbackLogs = null)
    {
        _start = start;
        Process = process;
        _dlls = dlls;
        _paths = paths;
        _log = log;
        _milliseconds = milliseconds ?? (() => Environment.TickCount64);
        _fallbackLogs = fallbackLogs ?? CoreLogFiles.FallbackFolder;
        StartedAt = DateTime.UtcNow;
        Finished = Task.Run(FollowAsync);
        _ = CheckModulesAsync();
        if (dlls.Any(dll => dll.Role == DllRole.Server))
        {
            _awake = PowerRequest.KeepSystemAwake($"Core game server {start.Label} (pid {process.Id}) is running");
            if (_awake is null)
            {
                _log.Write($"{start.Label}: Windows refused the power request; the PC may sleep on its idle timer while this server runs");
            }

            _ = TuneConsoleAsync();
        }
    }

    public GameProcess Process { get; }

    /// <summary>The build it runs.</summary>
    public BuildSettings Build => _start.Build;

    public int Id => Process.Id;

    public DateTime StartedAt { get; }

    /// <summary>The game's window came up (the launcher's window looks for it): from here on it is played, before that it loads.</summary>
    public bool HasWindow { get; internal set; }

    public Task<uint> Exited => Process.Exited;

    /// <summary>Completes when the server DLL logs "Server ready".</summary>
    public Task Ready => _ready.Task;

    public string? LogProblem => _logProblem;

    public long LogLines => Interlocked.Read(ref _logLines);

    public TimeSpan ProcessorTime => Process.ProcessorTime;

    /// <summary>Completes once the process has exited and its logs have been read to the end and moved.</summary>
    public Task Finished { get; }

    /// <summary>Set before <see cref="Finished"/> completes when it went down by itself.</summary>
    public GameCrash? Crash { get; private set; }

    public void Terminate()
    {
        _stopped = !Exited.IsCompleted;
        Process.Terminate();
    }

    public IReadOnlyList<int> UdpPorts() => Process.UdpPorts();

    private async Task FollowAsync()
    {
        var directory = Path.GetDirectoryName(_start.Build.ExecutablePath)!;
        LogTail Tail(DllRole role, string path)
        {
            var prefix = _dlls.Count > 1 ? $"[{role}] " : "";
            return new LogTail(path, line => OnLine(role, prefix + line));
        }

        var tails = _dlls.Select(dll => Tail(dll.Role, Path.Combine(directory, CoreDlls.LogFileName(dll.Role, Id)))).ToList();
        _sources = Sources(tails.Select(tail => tail.FilePath));
        _start.Output.Sources = _sources;
        var found = new HashSet<int>();

        // The logs that haven't appeared yet, by their place in tails. CoreClient.dll has no second place for its log.
        void FindFallbacks()
        {
            for (var index = 0; index < tails.Count; ++index)
            {
                var (role, tail) = (_dlls[index].Role, tails[index]);
                if (role == DllRole.Client || found.Contains(index))
                {
                    continue;
                }

                if (tail.Exists)
                {
                    found.Add(index);
                }
                else if (CoreLogFiles.Fallback(_fallbackLogs, Path.GetFileName(tail.FilePath), StartedAt) is { } path)
                {
                    found.Add(index);
                    tails[index] = Tail(role, path);
                    _sources = Sources(tails.Select(other => other.FilePath));
                    _start.Output.Sources = _sources;
                    _log.Write($"{_start.Label}: Core couldn't write {Path.GetFileName(path)} in {directory}, so it writes it in {_fallbackLogs}; its first line says why");
                }
            }
        }

        var server = _dlls.FindIndex(dll => dll.Role == DllRole.Server);
        var serverLogSeen = server < 0;
        var lockedReported = new HashSet<LogTail>();
        var exited = Process.Exited;
        while (!exited.IsCompleted)
        {
            FindFallbacks();
            var interval = _ready.Task.IsCompleted ? ReadyPollInterval : PollInterval;
            foreach (var tail in tails)
            {
                tail.Poll();
                if (tail.Locked && lockedReported.Add(tail))
                {
                    _start.Output.Write($"(launcher) {Path.GetFileName(tail.FilePath)} can't be read while the game runs: the DLL opened it without shared read. It is shown here after the process exits.");
                }
            }

            serverLogSeen = serverLogSeen || CheckServerLog(tails[server]);

            await Task.WhenAny(exited, Task.Delay(interval));
        }

        FindFallbacks();
        foreach (var tail in tails)
        {
            tail.Poll(final: true);
            tail.Close();
            if (!tail.Exists)
            {
                _start.Output.Write($"(launcher) {Path.GetFileName(tail.FilePath)} was never written");
            }
        }

        var code = await exited;
        var exitedAt = DateTime.UtcNow;
        _start.Output.Write($"(launcher) exited with 0x{code:X8}");
        _log.Write($"{_start.Label}: pid {Id} exited with 0x{code:X8} after {DateTime.UtcNow - StartedAt:hh\\:mm\\:ss}");
        _stop.Cancel();
        _awake?.Dispose();
        var logs = MoveLogs(tails);
        try
        {
            Crash = _stopped ? null : LookForCrash(code, exitedAt, logs);
        }
        catch (Exception exception)
        {
            // Whoever waits for Finished goes on without it.
            _log.Write($"{_start.Label}: couldn't look into its end: {exception.Message}");
        }
    }

    /// <summary>
    /// Whether it crashed, and what it was. Reads the engine's log now: the next start renames it. A hang ends with exit code
    /// 0, so only the log tells it from a game the player closed.
    /// </summary>
    private GameCrash? LookForCrash(uint code, DateTime exitedAt, List<string> logs)
    {
        if (!GameCrash.IsCrash(code) && code != 0)
        {
            return null;
        }

        var server = _dlls.Any(dll => dll.Role == DllRole.Server);
        var engineLog = EngineLog.Find(Path.Combine(server ? _paths.ServerSaved : Path.Combine(_paths.GameUserDir, "Saved"), "Logs"), StartedAt, exitedAt);
        var end = engineLog is null ? null : EngineLog.ReadEnd(engineLog);
        if (!GameCrash.IsCrash(code) && end is not { Hang: true } and not { Fatal: true })
        {
            return null;
        }

        if (engineLog is not null && EngineLog.Keep(engineLog, _paths.CoreLogs, Id) is { } kept)
        {
            logs.Add(kept);
        }

        var crash = new GameCrash(new DateTimeOffset(exitedAt).ToLocalTime(), code, exitedAt - StartedAt, end is { Hang: true }, end?.Cause ?? CrashCause.Unknown, logs);
        _log.Write($"{_start.Label}: that was a {(crash.Hang ? "hang" : "crash")}{(crash.Hint is { } hint ? $". {hint}" : "")}{(engineLog is null ? "; the game's own log wasn't found" : "")}");
        return crash;
    }

    /// <summary>
    /// True once the server's log is there. A log missing <see cref="LogTimeout"/> after Core.dll was seen loaded is
    /// <see cref="LogProblem"/>, said once.
    /// </summary>
    private bool CheckServerLog(LogTail log)
    {
        if (log.Exists)
        {
            _logProblem = null;
            return true;
        }

        var loadedAt = Interlocked.Read(ref _coreLoadedAt);
        if (_logProblem is null && loadedAt != 0 && _milliseconds() - loadedAt >= LogTimeout.TotalMilliseconds)
        {
            var problem = CoreLogFiles.NotWritten(Path.GetDirectoryName(log.FilePath)!);
            _log.Write($"{_start.Label}: {problem} (processor time so far: {ProcessorTime.TotalSeconds:0} s)");
            _start.Output.Write($"(launcher) {problem}");
            // Last: whoever sees it finds the lines in the logs.
            _logProblem = problem;
        }

        return false;
    }

    private void OnLine(DllRole role, string line)
    {
        _start.Output.Write(line);
        Interlocked.Increment(ref _logLines);
        if (role == DllRole.Server && !_ready.Task.IsCompleted && line.Contains(ReadyLine, StringComparison.Ordinal))
        {
            _ready.TrySetResult();
        }
    }

    private async Task CheckModulesAsync()
    {
        // Not cancelled by _stop: the wait ends by itself when the process exits, and then still says what it hadn't seen.
        var missing = await Process.WaitForModulesAsync([.. _dlls.Select(dll => dll.Path)], ModuleTimeout,
            seen: dll =>
            {
                _log.Write($"{_start.Label}: {Path.GetFileName(dll)} is loaded");
                if (_dlls.Any(own => own.Role == DllRole.Server && own.Path == dll))
                {
                    Interlocked.Exchange(ref _coreLoadedAt, _milliseconds());
                }
            });
        // Only Core.dll logs "Server ready": if even that one isn't listed, the list is wrong, not the DLLs.
        var listWrong = _ready.Task.IsCompleted && _dlls.Any(dll => dll.Role == DllRole.Server && missing.Contains(dll.Path));
        foreach (var dll in missing)
        {
            _log.Write($"{_start.Label}: {MissingModule(dll, Process.Exited.IsCompleted, listWrong)}");
        }
    }

    /// <summary>What the log says of a DLL not seen in the process by its exit, or after <see cref="ModuleTimeout"/>.</summary>
    internal static string MissingModule(string dll, bool exited, bool listWrong)
    {
        var name = Path.GetFileName(dll);
        if (exited)
        {
            return $"{name} was not seen loaded before the process exited";
        }

        return listWrong
            ? $"{name} isn't in the list of DLLs Windows gives for the process, but the server is ready, so Core runs in it"
            : $"{name} is NOT loaded after {ModuleTimeout.TotalSeconds:0} s, so the game runs without it. An antivirus may be blocking it: allow {Path.GetDirectoryName(dll)}, then start the game or server again";
    }

    private async Task TuneConsoleAsync()
    {
        try
        {
            var deadline = DateTime.UtcNow + ConsoleTimeout;
            var result = await Process.DisableQuickEditAsync(ConsoleTimeout, _stop.Token);
            if (result == ConsoleControl.QuickEditResult.Disabled)
            {
                _log.Write($"{_start.Label}: QuickEdit is off in its console, so a click there can't pause the server");
            }

            var remaining = deadline - DateTime.UtcNow;
            if (remaining > TimeSpan.Zero && await Process.TuneConsoleHostAsync(remaining, _stop.Token) > 0)
            {
                _log.Write($"{_start.Label}: its console host runs at full speed, above normal priority, like the server");
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>The tab's <see cref="LogChannel.Sources"/>: the DLL logs at <paramref name="paths"/>, in <see cref="_dlls"/>' order.</summary>
    private IReadOnlyList<LogSource> Sources(IEnumerable<string> paths) =>
        [.. _dlls.Zip(paths, (dll, path) => new LogSource(_dlls.Count > 1 ? $"[{dll.Role}] " : "", path))];

    /// <summary>Returns the logs there are, where they are now.</summary>
    private List<string> MoveLogs(List<LogTail> tails)
    {
        // Each log on its own: one that can't be moved (a crash reporter still holding it) used to leave the others
        // behind next to the exe too, and skip the clean-up.
        var paths = new List<string>();
        foreach (var tail in tails)
        {
            var path = tail.FilePath;
            if (tail.Exists)
            {
                try
                {
                    path = CoreLogFiles.Collect(tail.FilePath, _paths.CoreLogs);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _log.Write($"{_start.Label}: couldn't move {Path.GetFileName(tail.FilePath)} into {_paths.CoreLogs}: {exception.Message}; it stays in {Path.GetDirectoryName(tail.FilePath)}");
                }
            }

            paths.Add(path);
        }

        // The slot's next server may already have taken the tab over.
        _start.Output.ReplaceSources(_sources, Sources(paths));
        CoreLogFiles.Prune(_paths.CoreLogs, DateTime.UtcNow);
        return [.. paths.Where(File.Exists)];
    }

    public void Dispose()
    {
        _stop.Cancel();
        _awake?.Dispose();
        Process.Dispose();
    }
}
