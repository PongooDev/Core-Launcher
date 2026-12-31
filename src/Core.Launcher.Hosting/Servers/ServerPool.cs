using System.Globalization;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Processes;

namespace Core.Launcher.Hosting.Servers;

public interface IServerInstance : IDisposable
{
    int Id { get; }

    Task<uint> Exited { get; }

    Task Ready { get; }

    /// <summary>Completes after exit, once the instance's logs are read to the end.</summary>
    Task Finished { get; }

    /// <summary>
    /// What to say when the server's log, which <see cref="Ready"/> comes from, is missing, or null. The server itself may
    /// run well (CoreV2 #1252).
    /// </summary>
    string? LogProblem => null;

    /// <summary>The lines its logs have so far: with <see cref="ProcessorTime"/>, whether a slow start still moves.</summary>
    long LogLines => 0;

    TimeSpan ProcessorTime => TimeSpan.Zero;

    /// <summary>Once <see cref="Finished"/> has completed: it went down by itself, and what is known of it. Null when it didn't, or when only the exit code can tell.</summary>
    GameCrash? Crash => null;

    void Terminate();

    IReadOnlyList<int> UdpPorts();
}

public interface IServerStarter
{
    /// <summary>Null when a server can start now, otherwise why not (shown on waiting slots).</summary>
    string? Blocker();

    /// <summary>
    /// <see cref="Blocker()"/> for the server in slot <paramref name="instance"/>, whose build may be another slot's
    /// (Core-Launcher #18): a slot that can't start doesn't hold back the slots after it.
    /// </summary>
    string? Blocker(int instance) => Blocker();

    /// <summary>
    /// Null when another server may start beside the <paramref name="booting"/> ones that aren't ready yet, otherwise why
    /// not (<see cref="BootRoom"/>, Core-Launcher #33).
    /// </summary>
    string? BootBeside(int booting) => "servers start one at a time";

    IServerInstance Start(int instance);

    /// <summary>
    /// What this PC or the build has wrong that may be why the server in slot <paramref name="instance"/> stopped before
    /// it was ready, or null. Asked only after such a stop.
    /// </summary>
    string? FailureHint(int instance) => null;

    /// <summary>The folder of the build the server in slot <paramref name="instance"/> runs, or null when that isn't known.</summary>
    string? BuildFolder(int instance) => null;

    /// <summary>
    /// Whether the backend lists the matchmaking session of the server started at <paramref name="startedAt"/> in this
    /// slot (it may use the UDP <paramref name="ports"/> it bound). Must not block: the pool asks every tick.
    /// </summary>
    SessionCheck Session(int instance, DateTimeOffset startedAt, IReadOnlyList<int> ports);
}

public enum ServerState
{
    Waiting,
    Starting,

    /// <summary>Logged "Server ready" but its matchmaking session isn't listed yet, so clients can't find it.</summary>
    Registering,
    Ready,
    Stopping,
}

/// <param name="Failed">Its last start failed, or it crashed after it had been ready, and it hasn't been ready again since.</param>
/// <param name="Held">Stopped for its missing log: it waits long for its next start, unless the player restarts it or its build is in another folder.</param>
/// <param name="Crashes">How often a server in this slot has crashed since the launcher started or the player dismissed it (<see cref="ServerPool.DismissCrash"/>).</param>
/// <param name="LastCrash">The last of them.</param>
/// <param name="Recovering">Its last server crashed, and the next isn't ready yet.</param>
/// <param name="FailedStarts">How many starts in a row ended before the server was ready.</param>
/// <param name="TimedOut">The last of them took too long.</param>
/// <param name="Hint">What the player can do about the last of them, when the launcher knows (<see cref="IServerStarter.FailureHint"/>), or why it couldn't start at all.</param>
public sealed record ServerSlotView(int Instance, ServerState State, int? ProcessId, DateTimeOffset? Since, int Restarts, IReadOnlyList<int> Ports, string Note, bool Held = false, bool Failed = false,
    int Crashes = 0, GameCrash? LastCrash = null, bool Recovering = false, int FailedStarts = 0, bool TimedOut = false, string? Hint = null);

/// <summary>
/// Keeps <see cref="Instances"/> servers running while hosting is on: they boot together as far as the PC has room for it
/// (<see cref="IServerStarter.BootBeside"/>), otherwise the next one boots once the others are ready. A server that hasn't
/// logged "Server ready" within the ready timeout is restarted (with the default timeout only once it stands still, or
/// after <see cref="SlowReadyTimeout"/>: a busy PC took over 350 s for a healthy 15.00 server), and every exit is restarted after a backoff; after a
/// failed start a server boots only while no other does, so it can't take the others' share again and again. After
/// "Server ready" (it has bound its UDP port) a server still has to log in and register its matchmaking session before
/// clients can find it, so it only counts as ready once the backend lists that session; a backend without a session
/// listing, or one that doesn't list it within <see cref="SessionTimeout"/>, counts it ready anyway. A server
/// whose log is missing is ready once its session is listed; without one it is stopped and tried again after
/// <see cref="FirstLogRetry"/>, then every <see cref="LogRetry"/>: most likely the next start ends the same way, but what is
/// in the way may pass by itself, and nobody may be watching.
/// </summary>
public sealed class ServerPool : IDisposable
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PortRefresh = TimeSpan.FromSeconds(5);

    /// <summary>How long after "Server ready" to wait for the server's matchmaking session (it usually takes 35–75 s).</summary>
    public static readonly TimeSpan SessionTimeout = TimeSpan.FromSeconds(180);

    /// <summary>The ready timeout nobody chose. Any other is the host's own and is kept to the second.</summary>
    public static readonly TimeSpan DefaultReadyTimeout = TimeSpan.FromSeconds(180);

    /// <summary>How long a start may take under <see cref="DefaultReadyTimeout"/> while the server still moves.</summary>
    public static readonly TimeSpan SlowReadyTimeout = TimeSpan.FromMinutes(10);

    /// <summary>A booting server without a new log line and without <see cref="LeastWork"/> for this long stands still.</summary>
    private static readonly TimeSpan StillTime = TimeSpan.FromSeconds(30);

    /// <summary>The processor time that counts as work: a hung process still uses a little.</summary>
    private static readonly TimeSpan LeastWork = TimeSpan.FromSeconds(1);

    /// <summary>How long a server stopped for its missing log waits the first time.</summary>
    public static readonly TimeSpan FirstLogRetry = TimeSpan.FromMinutes(15);

    /// <summary>How long it waits after every further such stop in a row.</summary>
    public static readonly TimeSpan LogRetry = TimeSpan.FromMinutes(30);

    private readonly IServerStarter _starter;
    private readonly LogChannel _log;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly List<Slot> _slots = [];
    private int[] _instances = [];

    // What the slots taken away by turning hosting off had, for when it is on again.
    private readonly Dictionary<int, (int Count, GameCrash? Last)> _crashes = [];
    private DateTimeOffset _updatedAt;
    private ITimer? _timer;
    private int _waking;
    private volatile IReadOnlyList<ServerSlotView> _views = [];

    public ServerPool(IServerStarter starter, LogChannel log, TimeProvider time)
    {
        _starter = starter;
        _log = log;
        _time = time;
    }

    public bool Enabled { get; private set; }

    public int Instances => _instances.Length;

    public TimeSpan ReadyTimeout { get; private set; }

    public event Action? Changed;

    /// <summary>Raised after every tick, outside the pool's lock, so the host can act on the slots (Core-Launcher #18).</summary>
    public event Action? Ticked;

    /// <summary>Keeps servers 1 to <paramref name="instances"/>.</summary>
    public void Configure(int instances, TimeSpan readyTimeout) => Configure(Enumerable.Range(1, Math.Max(instances, 0)), readyTimeout);

    /// <summary>
    /// Keeps the servers numbered <paramref name="instances"/>: a slot outside them stops and goes, whichever its number,
    /// and the others keep running (Core-Launcher #27).
    /// </summary>
    public void Configure(IEnumerable<int> instances, TimeSpan readyTimeout)
    {
        lock (_gate)
        {
            _instances = [.. instances.Where(instance => instance > 0).Distinct().Order()];
            ReadyTimeout = readyTimeout;
        }
    }

    public void SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            if (Enabled == enabled)
            {
                return;
            }

            Enabled = enabled;
            _log.Write(enabled ? $"Hosting on: keeping {Instances} server(s) running" : "Hosting off: stopping the servers");
        }

        Tick();
    }

    public void StartTimer() => _timer ??= _time.CreateTimer(_ => Tick(), null, TimeSpan.Zero, TickInterval);

    /// <summary>
    /// Looks at the servers now instead of at the timer's next tick, on another thread: something they wait for may have
    /// happened. Does nothing before <see cref="StartTimer"/>.
    /// </summary>
    public void Wake()
    {
        if (_timer is null || Interlocked.Exchange(ref _waking, 1) == 1)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            Volatile.Write(ref _waking, 0);
            Tick();
        });
    }

    /// <summary>The servers as of the last change. Never waits: a tick holds the pool's lock while it starts a server, which reads the disk, and the window asks for this.</summary>
    public IReadOnlyList<ServerSlotView> Slots => _views;

    /// <summary>Updates <see cref="Slots"/>; the caller holds the lock.</summary>
    private void Publish() => _views = [.. _slots.Select(slot => slot.View())];

    /// <summary>Stops a server on purpose; it starts again right away, without counting as a failure. A held one starts too.</summary>
    public void Restart(int instance)
    {
        lock (_gate)
        {
            if (_slots.FirstOrDefault(slot => slot.Instance == instance) is { Server: not null } slot)
            {
                _log.Write($"Server {instance}: restart requested");
                slot.Stop(StopReason.Restart);
            }
            else if (_slots.FirstOrDefault(slot => slot.Instance == instance) is { Held: true } held)
            {
                _log.Write($"Server {instance}: restart requested");
                held.Release(_time.GetUtcNow());
            }

            Publish();
        }

        Tick();
    }

    /// <summary>The player has seen that server <paramref name="instance"/> crashed.</summary>
    public void DismissCrash(int instance)
    {
        lock (_gate)
        {
            if (_slots.FirstOrDefault(slot => slot.Instance == instance) is { } slot)
            {
                (slot.Crashes, slot.LastCrash) = (0, null);
            }

            Publish();
        }

        Changed?.Invoke();
    }

    /// <summary>Stops a specific server slot on purpose and removes it from the pool.</summary>
    public bool RemoveSlot(int instance)
    {
        Slot? removedSlot;
        lock (_gate)
        {
            removedSlot = _slots.FirstOrDefault(slot => slot.Instance == instance);
            if (removedSlot is null)
            {
                return false;
            }

            _log.Write($"Server {instance}: removal requested");
            removedSlot.Removing = true;
            removedSlot.Stop(StopReason.Removed);
            _slots.Remove(removedSlot);

            // Renumber remaining slots so instances remain contiguous 1..N
            for (var i = 0; i < _slots.Count; i++)
            {
                _slots[i].Instance = i + 1;
            }

            _instances = [.. Enumerable.Range(1, Math.Min(_instances.Length, _slots.Count))];
            Publish();
        }

        if (removedSlot.Server is { } server)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await server.Finished;
                }
                catch
                {
                }
                finally
                {
                    server.Dispose();
                }
            });
        }

        Tick();
        return true;
    }

    public void Tick()
    {
        bool changed;
        lock (_gate)
        {
            try
            {
                changed = Update(_time.GetUtcNow());
            }
            catch (Exception exception)
            {
                _log.Write($"Server pool: {exception}");
                changed = true;
            }

            Publish();
        }

        if (changed)
        {
            Changed?.Invoke();
        }

        Ticked?.Invoke();
    }

    private bool Update(DateTimeOffset now)
    {
        var changed = Reconcile(now);
        ShareBootTime(now);
        foreach (var slot in _slots.ToList())
        {
            changed |= Advance(slot, now);
        }

        foreach (var slot in _slots.Where(slot => slot is { Removed: true, Crashes: > 0 }))
        {
            _crashes[slot.Instance] = (slot.Crashes, slot.LastCrash);
        }

        _slots.RemoveAll(slot => slot.Removed);

        foreach (var slot in _slots.Where(slot => slot.Held && _starter.BuildFolder(slot.Instance) != slot.BuildFolder))
        {
            slot.Release(now);
            changed = true;
        }

        var booting = _slots.Where(slot => slot.Booting).ToList();
        var due = _slots.Where(slot => slot.Server is null && !slot.Removing && slot.NextStart <= now).ToList();
        var noRoom = booting.Count > 0 && due.Count > 0 ? _starter.BootBeside(booting.Count) : null;

        // The first slot due whose server can start now; a slot that can't (its build isn't ready) shows why and lets the
        // next one go. With one build for every slot they all wait on the same thing, which the first shows.
        Slot? next = null;
        string? firstBlocker = null;
        foreach (var slot in due)
        {
            if (booting.Count > 0 && (slot.Failures > 0 || slot.LogStops > 0 ? "its last start failed, so it starts alone" : noRoom) is { } alone)
            {
                changed |= slot.SetNote($"waiting for {Names(booting.Select(other => other.Instance))} to be ready: {alone}");
                continue;
            }

            if (_starter.Blocker(slot.Instance) is not { } blocker)
            {
                next = slot;
                break;
            }

            if (firstBlocker is null || blocker != firstBlocker)
            {
                changed |= slot.SetNote(blocker);
                firstBlocker ??= blocker;
            }
            else
            {
                changed |= slot.SetNote("waiting for its turn");
            }
        }

        foreach (var slot in _slots.Where(slot => slot.Server is null && !(slot.Held && slot.NextStart > now) && slot != next && (slot.NextStart > now || next is not null && slot.Instance > next.Instance)))
        {
            // The slots behind the one starting now are looked at again a tick later.
            changed |= slot.SetNote(slot.NextStart > now ? $"next start in {(slot.NextStart - now).TotalSeconds:0} s{(slot.Problem is { } problem ? $": {problem}" : "")}" : "waiting for its turn");
        }

        if (next is null)
        {
            return changed;
        }

        try
        {
            next.BuildFolder = _starter.BuildFolder(next.Instance);
            next.Begin(_starter.Start(next.Instance), now);
            _log.Write($"Server {next.Instance}: started (pid {next.Server!.Id})");
            _ = next.Server.Ready.ContinueWith(_ => Wake(), TaskScheduler.Default);
            _ = next.Server.Finished.ContinueWith(_ => Wake(), TaskScheduler.Default);
        }
        catch (Exception exception)
        {
            next.Failures++;
            next.NextStart = now + Backoff.Delay(next.Failures);
            next.Problem = exception.Message;
            next.FailedStarts++;
            (next.TimedOut, next.Hint) = (false, exception.Message);
            next.SetNote(exception.Message);
            _log.Write($"Server {next.Instance}: couldn't start: {exception.Message}");
        }

        return true;
    }

    /// <summary>
    /// Servers booting together share the PC, so each one's ready timeout runs at its share of the time: at worst they
    /// take as long as one after the other, and none is stopped for that.
    /// </summary>
    private void ShareBootTime(DateTimeOffset now)
    {
        var passed = now - _updatedAt;
        _updatedAt = now;
        var booting = _slots.Where(slot => slot.Booting).ToList();
        foreach (var slot in booting)
        {
            slot.BootTime += passed / booting.Count;
        }
    }

    /// <summary>"Server 1", "Servers 1 and 2", "Servers 1, 2 and 3".</summary>
    public static string Names(IEnumerable<int> instances)
    {
        var numbers = instances.ToList();
        return numbers.Count == 1 ? $"Server {numbers[0]}" : $"Servers {string.Join(", ", numbers.SkipLast(1))} and {numbers[^1]}";
    }

    private bool Reconcile(DateTimeOffset now)
    {
        IReadOnlyList<int> target = Enabled ? _instances : [];
        var changed = false;
        foreach (var instance in target)
        {
            if (_slots.All(slot => slot.Instance != instance))
            {
                _crashes.Remove(instance, out var before);
                _slots.Add(new Slot(instance) { NextStart = now, Crashes = before.Count, LastCrash = before.Last });
                changed = true;
            }
        }

        _slots.Sort((left, right) => left.Instance.CompareTo(right.Instance));
        foreach (var slot in _slots.Where(slot => !target.Contains(slot.Instance) && !slot.Removing))
        {
            slot.Removing = true;
            slot.Stop(StopReason.Removed);
            changed = true;
        }

        return changed;
    }

    private bool Advance(Slot slot, DateTimeOffset now)
    {
        if (slot.Server is not { } server)
        {
            slot.Removed = slot.Removing;
            return slot.Removed;
        }

        if (server.Finished.IsCompleted)
        {
            Finish(slot, server, now);
            return true;
        }

        if (server.Exited.IsCompleted || slot.State == ServerState.Stopping)
        {
            return slot.SetState(ServerState.Stopping);
        }

        if (slot.State == ServerState.Starting)
        {
            slot.Watch(now);
            if (server.Ready.IsCompleted)
            {
                slot.State = ServerState.Registering;
                slot.ServerReadyAt = now;
                slot.RefreshPorts(now);
                _log.Write($"Server {slot.Instance}: \"Server ready\" after {(now - slot.StartedAt).TotalSeconds:0} s{OnPorts(slot)}; waiting for its matchmaking session");
                Register(slot, now);
                return true;
            }

            if (server.LogProblem is { } logProblem)
            {
                return AdvanceWithoutLog(slot, now, logProblem);
            }

            if (OutOfTime(slot, now, TimeSpan.Zero))
            {
                slot.TimedOutAfter = now - slot.StartedAt;
                _log.Write($"Server {slot.Instance}: no \"Server ready\" after {(now - slot.StartedAt).TotalSeconds:0} s, restarting it");
                slot.Stop(StopReason.TimedOut);
                return true;
            }

            var slow = ReadyTimeout > TimeSpan.Zero && slot.BootTime >= ReadyTimeout;
            return slot.SetNote($"{(slow ? "still starting, this PC is slow" : "booting")}, {(now - slot.StartedAt).TotalSeconds:0} s");
        }

        if (slot.State == ServerState.Registering)
        {
            if (now - slot.PortsCheckedAt >= PortRefresh)
            {
                slot.RefreshPorts(now);
            }

            return Register(slot, now);
        }

        if (slot.State == ServerState.Ready && now - slot.PortsCheckedAt >= PortRefresh)
        {
            var before = string.Join(",", slot.Ports);
            slot.RefreshPorts(now);
            return slot.SetNote(slot.Ports.Count > 0 ? $"UDP {string.Join(", ", slot.Ports)}" : "") || before != string.Join(",", slot.Ports);
        }

        return false;
    }

    /// <summary>
    /// Whether a booting server has had its ready timeout, and <paramref name="extra"/> on top. One that still moves gets
    /// up to <see cref="SlowReadyTimeout"/>, unless the host chose the timeout.
    /// </summary>
    private bool OutOfTime(Slot slot, DateTimeOffset now, TimeSpan extra)
    {
        var limit = ReadyTimeout == DefaultReadyTimeout && now - slot.MovedAt < StillTime ? SlowReadyTimeout : ReadyTimeout;
        return ReadyTimeout > TimeSpan.Zero && slot.BootTime >= limit + extra;
    }

    /// <summary>
    /// A booting server whose "Server ready" can't be seen: its matchmaking session shows that it runs all the same. It gets
    /// the time for both steps, as the launcher can't tell one from the other.
    /// </summary>
    private bool AdvanceWithoutLog(Slot slot, DateTimeOffset now, string problem)
    {
        slot.RefreshPorts(now);
        if (_starter.Session(slot.Instance, slot.StartedAt, slot.Ports) == SessionCheck.Listed)
        {
            MakeReady(slot, now, "without its log: the backend lists its matchmaking session");
            return true;
        }

        if (OutOfTime(slot, now, SessionTimeout))
        {
            _log.Write($"Server {slot.Instance}: no log and no matchmaking session after {(now - slot.StartedAt).TotalSeconds:0} s, stopping it");
            slot.Stop(StopReason.NoLog);
            return true;
        }

        return slot.SetNote(problem);
    }

    /// <summary>Makes a registering server ready once its session is listed, or when there is no point waiting any longer.</summary>
    private bool Register(Slot slot, DateTimeOffset now)
    {
        var waited = now - slot.ServerReadyAt;
        switch (_starter.Session(slot.Instance, slot.StartedAt, slot.Ports))
        {
            case SessionCheck.Listed:
                MakeReady(slot, now, $"matchmaking session registered {waited.TotalSeconds:0} s after \"Server ready\"");
                return true;
            case SessionCheck.Unsupported:
                MakeReady(slot, now, "the backend doesn't list matchmaking sessions, so it counts as ready at \"Server ready\"");
                return true;
        }

        if (waited >= SessionTimeout)
        {
            MakeReady(slot, now, $"no matchmaking session listed {SessionTimeout.TotalSeconds:0} s after \"Server ready\", counting it as ready anyway");
            return true;
        }

        return slot.SetNote($"almost ready, {waited.TotalSeconds:0} s");
    }

    private void MakeReady(Slot slot, DateTimeOffset now, string how)
    {
        slot.State = ServerState.Ready;
        slot.Since = now;
        slot.Failures = 0;
        slot.FailedStarts = 0;
        slot.LogStops = 0;
        slot.WasReady = true;
        slot.Problem = null;
        slot.Crashed = false;
        slot.Recovering = false;
        slot.SetNote(slot.Ports.Count > 0 ? $"UDP {string.Join(", ", slot.Ports)}" : "");
        _log.Write($"Server {slot.Instance}: ready after {(now - slot.StartedAt).TotalSeconds:0} s{OnPorts(slot)} ({how})");
    }

    private static string OnPorts(Slot slot) => slot.Ports.Count > 0 ? $" on UDP {string.Join(", ", slot.Ports)}" : "";

    private void Finish(Slot slot, IServerInstance server, DateTimeOffset now)
    {
        var code = server.Exited.Result;
        var reason = slot.StopReason;
        var logProblem = server.LogProblem;
        var crash = server.Crash ?? (GameCrash.IsCrash(code) ? new GameCrash(now.ToLocalTime(), code, now - slot.StartedAt, false, CrashCause.Unknown, []) : null);
        server.Dispose();
        slot.Server = null;
        slot.State = ServerState.Waiting;
        slot.Since = null;
        slot.Ports = [];
        slot.StopReason = StopReason.None;

        if (slot.Removing)
        {
            slot.Removed = true;
            _log.Write($"Server {slot.Instance}: stopped");
            return;
        }

        slot.Restarts++;
        if (reason == StopReason.Restart)
        {
            slot.Problem = null;
            slot.FailedStarts = 0;
            slot.Recovering = false;
            slot.NextStart = now;
            return;
        }

        if (reason == StopReason.NoLog)
        {
            slot.Held = true;
            slot.NextStart = now + (slot.LogStops++ == 0 ? FirstLogRetry : LogRetry);
            var at = TimeZoneInfo.ConvertTime(slot.NextStart, _time.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture);
            slot.SetNote($"{logProblem ?? "it wrote no log"}. Trying again at {at}");
            _log.Write($"Server {slot.Instance}: stopped (no log); trying again at {at}, or when it is restarted or its build moves");
            return;
        }

        // A server the pool stopped for its timeout didn't go down by itself.
        if (reason == StopReason.None && crash is not null)
        {
            slot.Crashes++;
            slot.LastCrash = crash;
            slot.Recovering = true;
        }

        slot.Failures++;
        var delay = Backoff.Delay(slot.Failures);
        slot.NextStart = now + delay;
        _log.Write(reason == StopReason.TimedOut
            ? $"Server {slot.Instance}: stopped (ready timeout); next start in {delay.TotalSeconds:0} s"
            : $"Server {slot.Instance}: exited with 0x{code:X8}; next start in {delay.TotalSeconds:0} s");

        // A server that had been ready also exits after its match: nothing to explain.
        if (slot.WasReady)
        {
            slot.Problem = null;
            slot.Crashed = reason == StopReason.None && crash is not null;
            return;
        }

        var times = slot.Failures > 1 ? $" ({slot.Failures} failed starts in a row)" : "";
        var hint = _starter.FailureHint(slot.Instance) ?? logProblem;
        slot.FailedStarts++;
        (slot.TimedOut, slot.Hint) = (reason == StopReason.TimedOut, hint);
        slot.Problem = (reason == StopReason.TimedOut
            ? $"it wasn't ready after {slot.TimedOutAfter.TotalSeconds:0} s{times}"
            : $"it stopped before it was ready, 0x{code:X8}{times}")
            + $". {hint ?? "Its log may say why"}";
        if (hint is not null)
        {
            _log.Write($"Server {slot.Instance}: {hint}");
        }
    }

    /// <summary>Turns hosting off and waits for every server to exit and its logs to be read.</summary>
    public async Task StopAllAsync(TimeSpan timeout)
    {
        SetEnabled(false);
        List<Task> finishing;
        lock (_gate)
        {
            finishing = [.. _slots.Where(slot => slot.Server is not null).Select(slot => slot.Server!.Finished)];
        }

        await Task.WhenAny(Task.WhenAll(finishing), Task.Delay(timeout));
        Tick();
    }

    public void Dispose()
    {
        _timer?.Dispose();
        lock (_gate)
        {
            foreach (var slot in _slots)
            {
                slot.Server?.Terminate();
            }
        }
    }

    private enum StopReason
    {
        None,
        Restart,
        TimedOut,
        NoLog,
        Removed,
    }

    private sealed class Slot(int instance)
    {
        public int Instance { get; set; } = instance;

        public IServerInstance? Server { get; set; }

        public ServerState State { get; set; } = ServerState.Waiting;

        public DateTimeOffset StartedAt { get; private set; }

        /// <summary>Its share of the time since <see cref="StartedAt"/> (<see cref="ShareBootTime"/>).</summary>
        public TimeSpan BootTime { get; set; }

        /// <summary>When it last wrote to its log or did <see cref="LeastWork"/> while booting.</summary>
        public DateTimeOffset MovedAt { get; private set; }

        public TimeSpan TimedOutAfter { get; set; }

        private long _logLines;
        private TimeSpan _processorTime;

        public bool Booting => State is ServerState.Starting or ServerState.Registering;

        public DateTimeOffset? Since { get; set; }

        public DateTimeOffset NextStart { get; set; }

        public DateTimeOffset ServerReadyAt { get; set; }

        public DateTimeOffset PortsCheckedAt { get; private set; }

        public int Failures { get; set; }

        /// <summary>As <see cref="Failures"/>, without the exits after a match.</summary>
        public int FailedStarts { get; set; }

        public bool TimedOut { get; set; }

        public string? Hint { get; set; }

        public int Restarts { get; set; }

        public IReadOnlyList<int> Ports { get; set; } = [];

        public string Note { get; private set; } = "";

        /// <summary>Why the last start failed, shown while the slot waits for the next; null after one that worked.</summary>
        public string? Problem { get; set; }

        /// <summary>The last one went down by itself after it had been ready.</summary>
        public bool Crashed { get; set; }

        public int Crashes { get; set; }

        public GameCrash? LastCrash { get; set; }

        /// <summary>From a crash until the next server is ready.</summary>
        public bool Recovering { get; set; }

        /// <summary>Whether the server running, or stopped last, got as far as <see cref="ServerState.Ready"/>.</summary>
        public bool WasReady { get; set; }

        /// <summary>Stopped for its missing log and waiting for <see cref="NextStart"/> or <see cref="Release"/>.</summary>
        public bool Held { get; set; }

        /// <summary>How often in a row it was stopped for that.</summary>
        public int LogStops { get; set; }

        /// <summary>Where the build of its last start was.</summary>
        public string? BuildFolder { get; set; }

        public StopReason StopReason { get; set; }

        public bool Removing { get; set; }

        public bool Removed { get; set; }

        public void Begin(IServerInstance server, DateTimeOffset now)
        {
            Server = server;
            State = ServerState.Starting;
            StartedAt = now;
            BootTime = TimeSpan.Zero;
            MovedAt = now;
            _logLines = 0;
            _processorTime = TimeSpan.Zero;
            WasReady = false;
            Held = false;
            Since = now;
            Note = "booting";
        }

        public void Watch(DateTimeOffset now)
        {
            if (Server is not { } server || (server.LogLines == _logLines && server.ProcessorTime - _processorTime < LeastWork))
            {
                return;
            }

            (_logLines, _processorTime, MovedAt) = (server.LogLines, server.ProcessorTime, now);
        }

        public void Release(DateTimeOffset now)
        {
            Held = false;
            Failures = 0;
            FailedStarts = 0;
            LogStops = 0;
            Problem = null;
            Crashed = false;
            Recovering = false;
            NextStart = now;
        }

        public void Stop(StopReason reason)
        {
            if (Server is null || State == ServerState.Stopping)
            {
                return;
            }

            StopReason = reason;
            State = ServerState.Stopping;
            Note = "stopping";
            Server.Terminate();
        }

        public void RefreshPorts(DateTimeOffset now)
        {
            PortsCheckedAt = now;
            Ports = Server?.UdpPorts() ?? [];
        }

        public bool SetNote(string note)
        {
            if (Note == note)
            {
                return false;
            }

            Note = note;
            return true;
        }

        public bool SetState(ServerState state)
        {
            if (State == state)
            {
                return false;
            }

            State = state;
            Note = "stopping";
            return true;
        }

        public ServerSlotView View() => new(Instance, State, Server?.Id, Since, Restarts, Ports, Note, Held, Held || Crashed || Problem is not null,
            Crashes, LastCrash, Recovering, FailedStarts, TimedOut, Hint);
    }
}
