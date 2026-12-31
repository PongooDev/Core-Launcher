using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Native;

namespace Core.Launcher.Hosting.Backend;

/// <summary>
/// What the backend host runs. With <see cref="Start"/> false it only watches a backend already running on <see cref="Port"/>:
/// this PC's, or with <see cref="Remote"/> a friend's at <see cref="Host"/>.
/// </summary>
public sealed record BackendTarget(bool Start, string Node, string Folder, string DataFolder, int Port, string? Problem = null)
{
    public string Host { get; init; } = "127.0.0.1";

    /// <summary>A friend's backend: checked with GET /core/api/status, and it has no admin panel for this PC.</summary>
    public bool Remote { get; init; }

    /// <summary>The friend's name for it, for messages.</summary>
    public string RemoteName { get; init; } = "";

    /// <summary>A friend's backend reached over https:// (behind a TLS-terminating reverse proxy).</summary>
    public bool Secure { get; init; }

    /// <summary>Installed by the launcher, which can install it again when its files are damaged.</summary>
    public bool Managed { get; init; }

    public BackendEndpoint Endpoint => new(Host, Port, Secure);

    public static BackendTarget Running(int port) => new(false, "", "", "", port);

    public static BackendTarget Friend(BackendEndpoint endpoint, string name) =>
        new(false, "", "", "", endpoint.Port) { Host = endpoint.Host, Secure = endpoint.Secure, Remote = true, RemoteName = name };

    public static BackendTarget FriendProblem(string problem, string name) => new(false, "", "", "", 0, problem) { Remote = true, RemoteName = name };
}

/// <summary>Why a backend that exited with code 1 before it was listening stopped.</summary>
public enum BackendStartFailure
{
    PortInUse,
    PortReserved,
    Crashed,
}

public enum BackendState
{
    Stopped,
    Starting,
    Ready,
    Restarting,
    Unreachable,
    Failed,
}

/// <summary>
/// Runs Core-Backend as its README's "From a launcher" describes: <c>node src/main.js --port &lt;n&gt; --data &lt;folder&gt;</c>,
/// ready on "Listening on port &lt;n&gt;", exit 1 = port taken, exit 2 = bad options. Or watches one that is already running.
/// </summary>
public sealed partial class BackendHost : IAsyncDisposable
{
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StableAfter = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RemoteProbeInterval = TimeSpan.FromSeconds(5);
    private const int LastLinesKept = 30;
    private const string CouldNotStart = "Couldn't start: ";

    private readonly JobObject _job;
    private readonly LogChannel _output;
    private readonly LogChannel _log;
    private readonly Lock _gate = new();
    private readonly HttpClient _http;
    private BackendTarget _target = BackendTarget.Running(5595);
    private bool _localStatusReading;
    private CancellationTokenSource? _stop;
    private Task _run = Task.CompletedTask;

    /// <param name="http">Checks a friend's backend; null makes one (tests pass their own handler).</param>
    public BackendHost(JobObject job, LogChannel output, LogChannel log, HttpClient? http = null)
    {
        _job = job;
        _output = output;
        _log = log;
        _http = http ?? RemoteBackendCheck.CreateHttpClient();
    }

    public BackendState State { get; private set; } = BackendState.Stopped;

    public int? Port { get; private set; }

    /// <summary>The host the backend in use answers on: 127.0.0.1, or a friend's.</summary>
    public string Host { get; private set; } = "127.0.0.1";

    /// <summary>Where clients reach the backend in use, while it is ready.</summary>
    public BackendEndpoint? Endpoint => State == BackendState.Ready && Port is { } port ? new BackendEndpoint(Host, port, Target.Remote && Target.Secure) : null;

    /// <summary>The friend's backend's last check, while one is in use.</summary>
    public RemoteBackendStatus? RemoteStatus { get; private set; }

    /// <summary>This PC's backend as /core/api/status describes it (version and commit), read once each time it becomes
    /// ready and forgotten when it stops, so Home can say which code is running.</summary>
    public RemoteBackendStatus? LocalStatus { get; private set; }

    /// <summary>What the backend in use last said of itself, a friend's or this PC's.</summary>
    public RemoteBackendStatus? Status => Target.Remote ? RemoteStatus : LocalStatus;

    public string? Error { get; private set; }

    /// <summary>
    /// The managed backend last stopped because its own code is damaged or incomplete (a bluescreen, an antivirus):
    /// starting it again can't help, installing it again does.
    /// </summary>
    public bool NeedsRepair { get; private set; }

    /// <summary>The <see cref="BackendState.Failed"/> is an error in Core-Backend itself: not its port, its files, the drive or its options.</summary>
    public bool OwnFault { get; private set; }

    /// <summary>
    /// Whether this PC's backend lets other PCs connect, as it last said: "Remote access is on/off" at start (main.js) and
    /// "Remote access on/off" when the admin panel changes it (network.js). Null until it says, and for a backend whose
    /// output the launcher doesn't read (already running, a friend's).
    /// </summary>
    public bool? RemoteAccess { get; private set; }

    public int? ProcessId { get; private set; }

    /// <summary>The program that held the port when the backend last couldn't listen on it ("node.exe (pid 1234)"), if Windows said.</summary>
    public string? PortHolder { get; private set; }

    /// <summary>Core-Backend's admin panel, served by the backend itself; another PC has to sign in, once its host allows it.</summary>
    public const string AdminPath = "/admin";

    /// <summary>Core-Backend's registration portal page path.</summary>
    public const string RegisterPath = "/register";

    /// <summary>Core-Backend's player self-service portal page path.</summary>
    public const string PortalPath = "/portal";

    /// <summary>The admin panel of the backend in use (started here, already running or a friend's), or null while it isn't reachable.</summary>
    public string? AdminPanelUrl => State == BackendState.Ready ? PageUrl(AdminPath) : null;

    /// <summary>This PC's backend in use (started here or already running) while it is ready; null for a friend's.</summary>
    public BackendEndpoint? LocalEndpoint => State == BackendState.Ready && Port is { } port && !Target.Remote ? BackendEndpoint.Local(port) : null;

    /// <summary>The registration page of the backend in use (local or friend's).</summary>
    public string? RegisterUrl => PageUrl(RegisterPath);

    /// <summary>The player self-service portal page of the backend in use (local or friend's).</summary>
    public string? PortalUrl => PageUrl(PortalPath);

    private string? PageUrl(string path) => Target.Remote
        ? $"{(Target with { Port = State == BackendState.Ready && Port is { } port ? port : Target.Port }).Endpoint.Url}{path}"
        : State == BackendState.Ready && Port is { } local ? $"{BackendEndpoint.Local(local).Url}{path}" : null;

    public bool Running => !_run.IsCompleted;

    public event Action? Changed;

    public BackendTarget Target
    {
        get
        {
            lock (_gate)
            {
                return _target;
            }
        }
    }

    public void Configure(BackendTarget target)
    {
        lock (_gate)
        {
            _target = target;
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (!_run.IsCompleted)
            {
                return;
            }

            // The last run's failure goes before this one starts: WaitReadyAsync, called right after this, gave up on it.
            State = BackendState.Starting;
            Error = null;
            NeedsRepair = false;
            _stop = new CancellationTokenSource();
            var target = _target;
            var token = _stop.Token;
            _run = Task.Run(() => RunAsync(target, token));
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Runs the target until it is stopped or fails. Never throws: a run that did left "Starting…" up for good, and
    /// <see cref="StopAsync"/>, which waits for it, threw at every restart and as the launcher closed.
    /// </summary>
    private async Task RunAsync(BackendTarget target, CancellationToken stop)
    {
        try
        {
            await (target.Start ? SuperviseAsync(target, stop) : WatchAsync(target, stop));
        }
        catch (Exception exception)
        {
            _log.Write($"Backend: {exception}");
            ProcessId = null;
            Port = null;
            Fail($"Couldn't run Core-Backend: {exception.Message}");
        }
    }

    public async Task StopAsync()
    {
        Task run;
        lock (_gate)
        {
            _stop?.Cancel();
            run = _run;
        }

        await run;
    }

    public async Task RestartAsync()
    {
        await StopAsync();
        Start();
    }

    public async Task<bool> WaitReadyAsync(TimeSpan timeout, CancellationToken cancellation = default)
    {
        var deadline = DateTime.UtcNow + timeout;
        // Not disposed: a change may still be on its way to the handler as this returns.
        var changed = new SemaphoreSlim(0);
        void OnChanged() => changed.Release();
        Changed += OnChanged;
        try
        {
            while (State != BackendState.Ready)
            {
                if (DateTime.UtcNow >= deadline || State == BackendState.Failed || !Running)
                {
                    return false;
                }

                // Goes on at the change itself; the time is for a run that ends without one.
                await changed.WaitAsync(200, cancellation);
            }

            return true;
        }
        finally
        {
            Changed -= OnChanged;
        }
    }

    private async Task SuperviseAsync(BackendTarget target, CancellationToken stop)
    {
        var failures = 0;
        while (!stop.IsCancellationRequested)
        {
            if (Validate(target) is { } problem)
            {
                Fail(problem);
                return;
            }

            var exit = await RunOnceAsync(target, stop);
            if (exit is null)
            {
                return;
            }

            var (code, readyFor, lastLines) = exit.Value;
            switch (code)
            {
                // main.js exits 1 when it can't listen, but Node also exits 1 for anything thrown while the backend loads
                // its data (Core-Launcher #34: a data file left empty by a bluescreen read as "port in use" on every
                // port). Its output says which. Once it was listening, a 1 is a crash like any other and is restarted.
                case 1 when readyFor == TimeSpan.Zero:
                    PortHolder = null;
                    if (StartFailureKind(lastLines) == BackendStartFailure.PortInUse)
                    {
                        PortHolder = DescribeListener(target.Port);
                    }

                    NeedsRepair = target.Managed && IsCodeDamaged(lastLines);
                    Fail(ownFault: target.Managed && !NeedsRepair && IsOwnFault(lastLines), message: NeedsRepair
                        ? $"Core-Backend's files are damaged ({ErrorLine(lastLines)}). Try again downloads them again; your accounts and progress stay."
                        : StartFailure(target.Port, lastLines, PortHolder));
                    return;
                case 2:
                    Fail("Core-Backend refused its options (exit code 2); see the Backend log");
                    return;
            }

            failures = readyFor >= StableAfter ? 1 : failures + 1;
            var delay = Backoff.Delay(failures);
            _log.Write($"Backend exited with code {code}; restarting in {delay.TotalSeconds:0} s");
            Set(BackendState.Restarting, $"Core-Backend stopped ({ErrorLine(lastLines) ?? $"exit code {code}"}); starting it again in {delay.TotalSeconds:0} s. Logs → Backend has the rest.");
            try
            {
                await Task.Delay(delay, stop);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        Set(BackendState.Stopped, null);
    }

    /// <summary>Runs the backend until it exits (its exit code, how long it was ready and its last output lines) or until stopped (null).</summary>
    private async Task<(int Code, TimeSpan ReadyFor, IReadOnlyList<string> LastLines)?> RunOnceAsync(BackendTarget target, CancellationToken stop)
    {
        var info = new ProcessStartInfo(target.Node)
        {
            WorkingDirectory = target.Folder,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
            CreateNewProcessGroup = true,
        };
        info.ArgumentList.Add(Path.Combine("src", "main.js"));
        info.ArgumentList.Add("--port");
        info.ArgumentList.Add(target.Port.ToString());
        info.ArgumentList.Add("--data");
        info.ArgumentList.Add(target.DataFolder);

        Port = null;
        Host = "127.0.0.1";
        RemoteAccess = null;
        Set(BackendState.Starting, null);
        _log.Write($"Backend: starting {target.Node} {string.Join(' ', info.ArgumentList.Select(Processes.CommandLine.Quote))} in {target.Folder}");

        using var process = new Process { StartInfo = info };
        DateTime? readyAt = null;
        var lastLines = new Queue<string>();
        void Remember(string line)
        {
            if (line.Trim().Length == 0)
            {
                return;
            }

            lock (lastLines)
            {
                lastLines.Enqueue(line);
                if (lastLines.Count > LastLinesKept)
                {
                    lastLines.Dequeue();
                }
            }
        }

        process.OutputDataReceived += (_, line) =>
        {
            if (line.Data is null)
            {
                return;
            }

            _output.Write(line.Data);
            Remember(line.Data);
            if (readyAt is null && ListeningLine().Match(line.Data) is { Success: true } match)
            {
                readyAt = DateTime.UtcNow;
                Port = int.Parse(match.Groups[1].Value);
                _log.Write($"Backend: listening on port {Port}");
                Set(BackendState.Ready, null);
            }

            if (RemoteAccessIn(line.Data) is { } remote && remote != RemoteAccess)
            {
                RemoteAccess = remote;
                Changed?.Invoke();
            }
        };
        process.ErrorDataReceived += (_, line) =>
        {
            if (line.Data is not null)
            {
                _output.Write(line.Data);
                Remember(line.Data);
            }
        };

        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            Fail($"Couldn't start {target.Node}: {exception.Message}. Install Node.js 22 or newer, or set its path in Settings.");
            return null;
        }

        _job.Assign(process.SafeHandle);
        ProcessId = process.Id;
        _log.Write($"Backend: pid {process.Id}");

        // node has no window, so Windows 11 counts it as background work and runs it at EcoQoS; the servers and
        // clients wait on its answers (matchmaking, MCP, XMPP), so it gets the servers' treatment.
        if (!ProcessPower.ExemptFromPowerThrottling(process.SafeHandle) | !ProcessPower.RaisePriority(process.SafeHandle))
        {
            _log.Write("Backend: Windows refused the power throttling opt-out or the above normal priority; it may answer slower while the launcher is in the background");
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(stop);
        }
        catch (OperationCanceledException)
        {
            await StopProcessAsync(process);
            ProcessId = null;
            Port = null;
            Set(BackendState.Stopped, null);
            return null;
        }

        // The parameterless wait also waits for the output pipes to drain, so the last lines are all in.
        process.WaitForExit();
        ProcessId = null;
        Port = null;
        string[] last;
        lock (lastLines)
        {
            last = [.. lastLines];
        }

        return (process.ExitCode, readyAt is { } ready ? DateTime.UtcNow - ready : TimeSpan.Zero, last);
    }

    private async Task StopProcessAsync(Process process)
    {
        if (ConsoleControl.SendCtrlBreak(process.Id))
        {
            using var timeout = new CancellationTokenSource(StopTimeout);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
                _log.Write($"Backend: stopped (exit code {process.ExitCode})");
                return;
            }
            catch (OperationCanceledException)
            {
            }
        }

        try
        {
            process.Kill(true);
        }
        catch (InvalidOperationException)
        {
        }

        await process.WaitForExitAsync();
        _log.Write("Backend: killed");
    }

    private async Task WatchAsync(BackendTarget target, CancellationToken stop)
    {
        if (target.Remote)
        {
            await WatchFriendAsync(target, stop);
            return;
        }

        Host = "127.0.0.1";
        Port = target.Port;
        _log.Write($"Backend: using the one already running on port {target.Port}");
        while (!stop.IsCancellationRequested)
        {
            var reachable = await AcceptsConnectionsAsync(target.Port, stop);
            Set(reachable ? BackendState.Ready : BackendState.Unreachable, reachable ? null : $"Nothing is listening on port {target.Port}");
            try
            {
                await Task.Delay(ProbeInterval, stop);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        Port = null;
        Set(BackendState.Stopped, null);
    }

    /// <summary>Checks a friend's backend now and then, so Home can say whether it is up before the game starts.</summary>
    private async Task WatchFriendAsync(BackendTarget target, CancellationToken stop)
    {
        RemoteStatus = null;
        if (target.Problem is { } problem)
        {
            Fail(problem);
            return;
        }

        Host = target.Host;
        Port = target.Port;
        _log.Write($"Backend: using {(target.RemoteName.Length > 0 ? target.RemoteName + "'s" : "a friend's")} backend at {target.Endpoint}");
        Set(BackendState.Starting, null);
        string? reported = null;
        while (!stop.IsCancellationRequested)
        {
            RemoteBackendStatus status;
            try
            {
                status = await RemoteBackendCheck.CheckAsync(_http, target.Endpoint, stop);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            RemoteStatus = status;
            if (status.Message != reported)
            {
                reported = status.Message;
                _log.Write($"Backend: {status.Message}");
            }

            Set(status.Reachable ? BackendState.Ready : BackendState.Unreachable, status.Reachable ? null : status.Message);
            try
            {
                await Task.Delay(RemoteProbeInterval, stop);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        Port = null;
        RemoteStatus = null;
        Set(BackendState.Stopped, null);
    }

    private static async Task<bool> AcceptsConnectionsAsync(int port, CancellationToken stop)
    {
        using var client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            await client.ConnectAsync("127.0.0.1", port, timeout.Token);
            return true;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    public static string? Validate(BackendTarget target)
    {
        if (target.Problem is not null)
        {
            return target.Problem;
        }

        if (string.IsNullOrWhiteSpace(target.Node))
        {
            return "Node.js isn't set (Settings → Backend): enter node, or the path of node.exe";
        }

        if (target.Folder.Length == 0)
        {
            return "The Core-Backend folder isn't set (Settings → Backend)";
        }

        if (!File.Exists(Path.Combine(target.Folder, "src", "main.js")))
        {
            return $"{target.Folder} isn't a Core-Backend checkout (no src\\main.js)";
        }

        if (!Directory.Exists(Path.Combine(target.Folder, "node_modules")))
        {
            return $"Core-Backend's dependencies aren't installed: run npm install in {target.Folder}";
        }

        return null;
    }

    private void Fail(string message, bool ownFault = false)
    {
        OwnFault = ownFault;
        _log.Write($"Backend: {message}");
        Set(BackendState.Failed, message);
    }

    private void Set(BackendState state, string? error)
    {
        if (State == state && Error == error)
        {
            return;
        }

        State = state;
        Error = error;
        if (!Target.Remote)
        {
            if (state == BackendState.Ready) _ = ReadLocalStatusAsync();
            else LocalStatus = null;
        }

        Changed?.Invoke();
    }

    private async Task ReadLocalStatusAsync()
    {
        if (Port is not { } port || LocalStatus is not null || _localStatusReading) return;
        _localStatusReading = true;
        try
        {
            // One retry: the backend has just said it is listening, and its route may take a moment. The backend can also
            // stop while the check runs, so the answer is kept only for the one that is still up.
            for (var attempt = 0; attempt < 2 && LocalStatus is null; attempt++)
            {
                if (attempt > 0) await Task.Delay(TimeSpan.FromSeconds(2));
                if (State != BackendState.Ready || Port != port) return;
                var status = await RemoteBackendCheck.CheckAsync(_http, BackendEndpoint.Local(port));
                if (status.Reachable && State == BackendState.Ready && Port == port) LocalStatus = status;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            // The port is probed every second anyway; the version is a nicety, not something to log.
        }
        finally
        {
            _localStatusReading = false;
        }
    }

    /// <summary>Why a backend that exited with code 1 before it was listening stopped, from its last output lines.</summary>
    internal static BackendStartFailure StartFailureKind(IReadOnlyList<string> lines)
    {
        // main.js: "Port <n> is already in use" for EADDRINUSE, error.message ("listen EACCES: permission denied ...") otherwise.
        if (lines.Any(line => line.Contains("is already in use", StringComparison.Ordinal) || line.Contains("EADDRINUSE", StringComparison.Ordinal)))
        {
            return BackendStartFailure.PortInUse;
        }

        // "listen EACCES", not a data file's "EACCES: permission denied, open ...".
        return lines.Any(line => line.Contains("listen EACCES", StringComparison.Ordinal)) ? BackendStartFailure.PortReserved : BackendStartFailure.Crashed;
    }

    /// <summary>Whether nothing on the PC explains it: a taken port, a file Windows doesn't let it read or write, a full drive.</summary>
    internal static bool IsOwnFault(IReadOnlyList<string> lines) => StartFailureKind(lines) == BackendStartFailure.Crashed
        && !lines.Any(line => line.Contains("EACCES", StringComparison.Ordinal) || line.Contains("EPERM", StringComparison.Ordinal) || line.Contains("EBUSY", StringComparison.Ordinal) || line.Contains("ENOSPC", StringComparison.Ordinal));

    /// <summary>
    /// Whether Node couldn't load the backend's code: a file missing, or empty or full of zeros after a bluescreen. Not a
    /// data file, whose errors come from JSON.parse ("Unexpected end of JSON input") or main.js.
    /// </summary>
    internal static bool IsCodeDamaged(IReadOnlyList<string> lines) => lines.Any(line =>
        line.Contains("ERR_MODULE_NOT_FOUND", StringComparison.Ordinal)
        || line.Contains("Cannot find module", StringComparison.Ordinal)
        || line.Contains("ERR_INVALID_PACKAGE_CONFIG", StringComparison.Ordinal)
        || line.Contains("does not provide an export named", StringComparison.Ordinal)
        || line.Contains("SyntaxError: Invalid or unexpected token", StringComparison.Ordinal));

    /// <summary>The message for a backend that exited with code 1 before it was listening.</summary>
    /// <param name="holder">The program listening on the port, when it is taken and Windows said which.</param>
    internal static string StartFailure(int port, IReadOnlyList<string> lines, string? holder = null) => StartFailureKind(lines) switch
    {
        BackendStartFailure.PortInUse => $"Port {port} is already in use{(holder is null ? "" : $" by {holder}")}. If Core-Backend is already running, choose \"Already running\" in Settings → Backend.",
        // Windows keeps port ranges for Hyper-V, WSL and Docker (netsh interface ipv4 show excludedportrange protocol=tcp),
        // picked again at each start, so a port that worked yesterday can be refused after a restart.
        BackendStartFailure.PortReserved => $"Windows won't let Core-Backend use port {port}: it is reserved for Hyper-V, WSL or Docker since Windows started. Choose another port in Settings → Backend.",
        _ => ErrorLine(lines) is { } error
            ? $"Core-Backend stopped while starting: {error}. Logs → Backend has the rest."
            : "Core-Backend stopped while starting (exit code 1). Logs → Backend has the rest.",
    };

    /// <summary>The error a crashed backend printed: Node's "SyntaxError: ..." line after its stack, else its last line.</summary>
    private static string? ErrorLine(IReadOnlyList<string> lines)
    {
        var error = lines.LastOrDefault(line => ErrorNameLine().IsMatch(line))
            ?? lines.LastOrDefault(line => !char.IsWhiteSpace(line[0]) && !line.StartsWith("Node.js v", StringComparison.Ordinal));
        if (error is null)
        {
            return null;
        }

        // main.js (Core-Backend after Core-Launcher #34) logs "Couldn't start: <why>" before it exits.
        error = BackendLogPrefix().Replace(error, "").Trim().TrimEnd('.');
        if (error.StartsWith(CouldNotStart, StringComparison.Ordinal))
        {
            error = error[CouldNotStart.Length..];
        }

        return error.Length > 300 ? error[..300] + "…" : error;
    }

    private static string? DescribeListener(int port)
    {
        if (port <= 0 || TcpTable.ListenerOf(port) is not { } processId)
        {
            return null;
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            return $"{process.ProcessName}.exe (pid {processId})";
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return $"pid {processId}";
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _http.Dispose();
    }

    /// <summary>log.js's "[12:34:56.789] [Core] " before each of the backend's own lines.</summary>
    [GeneratedRegex(@"^\[\d\d:\d\d:\d\d\.\d+\] \[[^\]]+\] ")]
    private static partial Regex BackendLogPrefix();

    [GeneratedRegex(@"^\s*(?:Uncaught\s+)?(?:[A-Z]\w*)?(?:Error|Exception)\b")]
    private static partial Regex ErrorNameLine();

    [GeneratedRegex(@"Listening on port (\d+)")]
    private static partial Regex ListeningLine();

    /// <summary>On or off from a backend line saying its remote access ("Remote access is on: ..." at start, "Remote access off" from the admin panel); null for any other line.</summary>
    internal static bool? RemoteAccessIn(string line) =>
        RemoteAccessLine().Match(line) is { Success: true } match ? match.Groups[1].Value == "on" : null;

    [GeneratedRegex(@"\bRemote access (?:is )?(on|off)\b")]
    private static partial Regex RemoteAccessLine();
}
