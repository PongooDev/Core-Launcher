using System.Diagnostics;

namespace Core.Launcher.Hosting.Discord;

/// <summary>
/// Keeps the player's Discord activity at what the launcher last asked for (<see cref="Show"/>). It connects to Discord
/// only when it has something new to show: when Discord isn't running, or its pipe closed, it stays quiet until the next
/// change or <see cref="Reconnect"/> and tries again then. It keeps within Discord's limit on updates (<see cref="MaxUpdates"/>
/// in <see cref="UpdateWindow"/>): over it, the latest activity goes out once there is room. Inert while <see cref="ApplicationId"/> is empty.
/// </summary>
public sealed class DiscordPresence : IAsyncDisposable
{
    /// <summary>
    /// Core's application on the Discord Developer Portal (https://discord.com/developers/applications): the presence
    /// shows under its name ("Playing Core") with its art assets (<see cref="DiscordArt"/>). Created by MrPodge6 for Core
    /// (CoreV2 #467) and approved by the owner. Empty, the presence is off and nothing touches Discord or the backend.
    /// </summary>
    public const string ApplicationId = "1571859629510631545";

    /// <summary>The buttons under every activity; Discord takes two at most.</summary>
    public static readonly IReadOnlyList<DiscordButton> Buttons = [new("Join the Discord", CoreLinks.Discord), new("Get Core", CoreLinks.Releases)];

    /// <summary>Discord takes 5 activity updates in 20 seconds.</summary>
    public const int MaxUpdates = 5;

    public static readonly TimeSpan UpdateWindow = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan ClearTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);

    private readonly string _applicationId;
    private readonly Func<CancellationToken, Task<IDiscordConnection?>> _open;
    private readonly int _processId;
    private readonly Action<string> _log;
    private readonly TimeSpan _window;
    private readonly Queue<long> _updates = new();
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private TaskCompletionSource _turnedOff = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DiscordActivity? _wanted;
    private Task _pump = Task.CompletedTask;
    private IDiscordConnection? _connection;
    private DiscordActivity? _shown;

    // The activity last sent with the buttons and its command's nonce, and the one Discord refused with them.
    private (DiscordActivity Activity, string Nonce)? _withButton;
    private DiscordActivity? _refusedWithButton;
    private bool _pumping;
    private bool _announced;

    public DiscordPresence(string applicationId, Action<string> log)
        : this(applicationId, Environment.ProcessId, log, null)
    {
    }

    /// <param name="open">Opens a connection; null opens Discord's pipe (<see cref="DiscordPipe.OpenAsync(string, Action{string}, CancellationToken)"/>).</param>
    /// <param name="window">Instead of <see cref="UpdateWindow"/> (tests).</param>
    public DiscordPresence(string applicationId, int processId, Action<string> log, Func<CancellationToken, Task<IDiscordConnection?>>? open, TimeSpan? window = null)
    {
        _window = window ?? UpdateWindow;
        _applicationId = applicationId.Trim();
        _processId = processId;
        _log = log;
        _open = open ?? (async cancellation => await DiscordPipe.OpenAsync(_applicationId, log, cancellation));
    }

    /// <summary>The launcher has an application id, so it shows a presence at all.</summary>
    public bool Enabled => _applicationId.Length > 0;

    /// <summary>Completes once what was last asked for has been sent, or couldn't be (for tests).</summary>
    public Task Idle
    {
        get
        {
            lock (_gate)
            {
                return _pump;
            }
        }
    }

    /// <summary>
    /// Shows <paramref name="activity"/>, or clears it and lets go of Discord for null. Returns at once; the pipe is written
    /// off the caller's thread. Asking again for what was last asked for does nothing.
    /// </summary>
    public void Show(DiscordActivity? activity)
    {
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            if (Equals(activity, _wanted) || _stop.IsCancellationRequested)
            {
                return;
            }

            if (activity is null)
            {
                _turnedOff.TrySetResult();
            }
            else if (_wanted is null)
            {
                _turnedOff = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            _wanted = activity;
            StartPump();
        }
    }

    /// <summary>
    /// Tries once more to show what was last asked for when Discord didn't have it: it wasn't running then, or was restarted
    /// since. Free when it is connected, and next to free when Discord isn't running. Called when something else happens
    /// anyway (the player comes back to the launcher), never on a timer.
    /// </summary>
    public void Reconnect()
    {
        lock (_gate)
        {
            if (Enabled && _wanted is not null && _connection is not { Connected: true } && !_stop.IsCancellationRequested)
            {
                StartPump();
            }
        }
    }

    /// <summary>The caller holds the lock.</summary>
    private void StartPump()
    {
        if (!_pumping)
        {
            _pumping = true;
            _pump = Task.Run(PumpAsync);
        }
    }

    /// <summary>
    /// Discord refused a command. If it was the activity last sent, with its buttons, it is sent once more without: the
    /// buttons may be what Discord doesn't take, and the player keeps their status. The next activity has them again.
    /// </summary>
    private void OnRefused(string? nonce)
    {
        lock (_gate)
        {
            if (_withButton is not { } sent || (nonce is not null && nonce != sent.Nonce) || !Equals(sent.Activity, _wanted) || _stop.IsCancellationRequested)
            {
                return;
            }

            _withButton = null;
            _refusedWithButton = sent.Activity;
            _shown = null;
            StartPump();
        }
    }

    /// <summary>Sends what is wanted until what Discord shows is the latest of it; one at a time, ending when there is nothing new.</summary>
    private async Task PumpAsync()
    {
        while (true)
        {
            DiscordActivity? next;
            Task turnedOff;
            lock (_gate)
            {
                turnedOff = _turnedOff.Task;
                next = _wanted;
                if (_connection is { Connected: true } ? Equals(next, _shown) : next is null)
                {
                    _pumping = false;
                    return;
                }
            }

            try
            {
                if (next is not null && Wait() is var wait && wait > TimeSpan.Zero)
                {
                    // Turning it off doesn't wait. Afterwards the latest activity goes out, not this one.
                    await Task.WhenAny(Task.Delay(wait, _stop.Token), turnedOff);
                    _stop.Token.ThrowIfCancellationRequested();
                    continue;
                }

                await ApplyAsync(next, _stop.Token);
            }
            catch (Exception exception)
            {
                lock (_gate)
                {
                    _pumping = false;
                }

                if (exception is OperationCanceledException)
                {
                    return;
                }

                throw;
            }

            lock (_gate)
            {
                // Couldn't send it: wait for the next change before trying Discord again.
                if (_connection is not { Connected: true } && Equals(next, _wanted) && next is not null)
                {
                    _pumping = false;
                    return;
                }
            }
        }
    }

    /// <summary>How long until Discord takes another update; only the pump calls it.</summary>
    private TimeSpan Wait()
    {
        while (_updates.TryPeek(out var sent) && Stopwatch.GetElapsedTime(sent) >= _window)
        {
            _updates.Dequeue();
        }

        return _updates.Count < MaxUpdates ? TimeSpan.Zero : _window - Stopwatch.GetElapsedTime(_updates.Peek());
    }

    private async Task ApplyAsync(DiscordActivity? activity, CancellationToken cancellation)
    {
        if (_connection is { Connected: false } closed)
        {
            await DropAsync(closed, "Discord Rich Presence: Discord closed its pipe; the presence comes back with the next change once it runs again");
        }

        if (activity is null)
        {
            // Off: clear what Discord shows and let go of the pipe.
            if (_connection is { } connection)
            {
                await TrySendAsync(connection, null, cancellation);
                await DropAsync(connection, null);
            }

            return;
        }

        if (_connection is null)
        {
            var opened = await _open(cancellation);
            if (opened is null)
            {
                return;
            }

            lock (_gate)
            {
                _connection = opened;
                _shown = null;
                _withButton = null;
                opened.Refused += OnRefused;
            }

            if (!_announced)
            {
                _announced = true;
                _log("Discord Rich Presence: connected to Discord");
            }
        }

        // Before it is sent: Discord's refusal can arrive before the send returns.
        var nonce = Guid.NewGuid().ToString();
        bool button;
        lock (_gate)
        {
            button = !Equals(activity, _refusedWithButton);
            _refusedWithButton = null;
            _withButton = button ? (activity, nonce) : null;
            _shown = activity;
        }

        _updates.Enqueue(Stopwatch.GetTimestamp());
        if (await TrySendAsync(_connection, activity, cancellation, nonce, button ? Buttons : null))
        {
            return;
        }

        await DropAsync(_connection, null);
    }

    private async Task<bool> TrySendAsync(IDiscordConnection connection, DiscordActivity? activity, CancellationToken cancellation, string? nonce = null, IReadOnlyList<DiscordButton>? buttons = null)
    {
        // A Discord that stopped reading its pipe would hold the write: it is dropped like a closed one.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(SendTimeout);
        try
        {
            await connection.SendAsync(DiscordOpcode.Frame, DiscordIpc.SetActivity(_processId, activity, nonce ?? Guid.NewGuid().ToString(), buttons), timeout.Token);
            return true;
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task DropAsync(IDiscordConnection connection, string? message)
    {
        connection.Refused -= OnRefused;
        lock (_gate)
        {
            if (_connection == connection)
            {
                _connection = null;
                _shown = null;
            }
        }

        if (message is not null)
        {
            _log(message);
            _announced = false;
        }

        await connection.DisposeAsync();
    }

    /// <summary>Clears the activity (briefly waiting for Discord) and closes the pipe.</summary>
    public async ValueTask DisposeAsync()
    {
        Task pump;
        lock (_gate)
        {
            pump = _pump;
        }

        await _stop.CancelAsync();
        try
        {
            await pump;
        }
        catch (OperationCanceledException)
        {
        }

        if (_connection is { } connection)
        {
            using var timeout = new CancellationTokenSource(ClearTimeout);
            try
            {
                if (connection.Connected)
                {
                    await TrySendAsync(connection, null, timeout.Token);
                }
            }
            catch (OperationCanceledException)
            {
            }

            await DropAsync(connection, null);
        }

        _stop.Dispose();
    }
}
