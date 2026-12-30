using System.ComponentModel;
using System.Text.Json;

namespace Core.Launcher.Hosting.Components;

public enum OwnUpdateStage
{
    /// <summary>Nothing newer, or nobody has asked yet.</summary>
    None,

    /// <summary>A newer release is known; it goes in as soon as nothing of the player's runs.</summary>
    Waiting,

    /// <summary>It is being downloaded and put in, and the launcher restarts right after.</summary>
    Updating,

    /// <summary>It couldn't be put in: this version goes on, and the next start tries again.</summary>
    Failed,

    /// <summary>The new exe was started; this one closes.</summary>
    Restarting,
}

/// <summary>
/// Keeps the launcher on its newest release without asking: at the start before anything of the player's runs, later as
/// soon as nothing does. A match is never interrupted, and a failure never keeps anybody from playing: the version that
/// runs goes on, and the next start tries again.
/// </summary>
public sealed class OwnUpdate(LauncherUpdater updater, TimeProvider time, Action<string> log)
{
    /// <summary>How often an open launcher looks for a release. GitHub answers 60 questions an hour, the DLLs' and the backend's among them.</summary>
    internal static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);

    /// <summary>Nothing has run for this long: a game that is started again right away isn't cut off.</summary>
    internal static readonly TimeSpan Quiet = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new();
    private CancellationTokenSource? _background;
    private CancellationTokenSource? _asked;
    private bool _working;
    private bool _loading;
    private string? _prepared;
    private string? _failed;
    private DateTimeOffset? _quietSince;
    private DateTimeOffset _checked = DateTimeOffset.MinValue;

    /// <summary>How long the start waits for the download; on a slower line it goes on beside the backend and Play.</summary>
    internal TimeSpan StartLimit { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>Whether something of the player's runs that the restart would end (a game, a server with players).</summary>
    public required Func<bool> InUse { get; init; }

    /// <summary>Whether the window has something the restart would lose (unsaved settings, an open question). Called on any thread.</summary>
    public Func<bool>? Occupied { get; set; }

    /// <summary>What <see cref="InUse"/> found, for the menu's second line ("your game is open"); null when nothing does.</summary>
    public Func<string?>? Reason { get; init; }

    /// <summary>Starts the new exe (its path, the release's tag) and closes this launcher; set by the app, and without it nothing updates by itself.</summary>
    public Func<string, string, Task>? Restart { get; set; }

    /// <summary>
    /// Waits until the player has seen that the launcher closes for an update; set by the window. The new exe goes in only after it.
    /// </summary>
    public Func<Task>? Shown { get; set; }

    /// <summary>The release this launcher was just restarted for: not again, or a release whose exe says another version would restart it forever.</summary>
    public string? UpdatedTo { get; set; }

    public OwnUpdateStage Stage { get; private set; }

    /// <summary>Why the last try failed.</summary>
    public string? Problem { get; private set; }

    public event Action? Changed;

    /// <summary>The version that goes in, as people read it: "2.0.1". Empty when there is none.</summary>
    public string NewVersion => updater.Available is { } release ? Name(release) : "";

    /// <summary>How much of the download is here, 0 to 100; null when that isn't known, or nothing downloads.</summary>
    public int? Percent { get; private set; }

    /// <summary>The download is what everything waits for, and <see cref="GiveWay"/> ends that wait.</summary>
    public bool CanGiveWay => _loading && Stage == OwnUpdateStage.Updating;

    /// <summary><see cref="Percent"/> changed. Apart from <see cref="Changed"/>, which makes the whole window look at everything again.</summary>
    public event Action? Progressed;

    public bool ByItself => updater.Executable is not null && Restart is not null;

    /// <summary>What to say about it: "Updating Core to 2.0.1…". Empty when there is nothing to say.</summary>
    public string Text => updater.Available is not { } release ? "" : Stage switch
    {
        OwnUpdateStage.Updating or OwnUpdateStage.Restarting => $"Updating Core to {Name(release)}…",
        OwnUpdateStage.Waiting when _loading => $"Downloading Core {Name(release)}. The launcher restarts itself once it is here.",
        OwnUpdateStage.Waiting => $"Core {Name(release)} waits: {Why}. It installs itself after that. Click to update now.",
        OwnUpdateStage.Failed => $"Core {Name(release)} couldn't be installed: {Problem}. The next start tries again.",
        _ => $"Core {Name(release)} is available.",
    };

    /// <summary><see cref="Text"/> in the menu's two lines.</summary>
    public string ShortText => updater.Available is not { } release ? "" : Stage switch
    {
        OwnUpdateStage.Waiting when _loading => $"Downloading Core {Name(release)}…",
        OwnUpdateStage.Waiting => $"Core {Name(release)} waits: {Why}",
        OwnUpdateStage.Failed => $"Core {Name(release)} didn't install. Try again",
        _ => Text,
    };

    private string Why => Reason?.Invoke() ?? (InUse() ? "a match runs" : Occupied?.Invoke() == true ? "something is still open" : "a few seconds");

    private static string Name(Release release) => release.Tag.TrimStart('v', 'V');

    private Release? Pending => updater.Available is { } release && release.Tag != UpdatedTo && release.Tag != _failed ? release : null;

    /// <summary>
    /// At the start, before the backend, the servers and Play: true when the launcher restarts and nothing else may start.
    /// </summary>
    public async Task<bool> AtStartAsync(CancellationToken cancellation)
    {
        if (!ByItself || !Take())
        {
            return false;
        }

        try
        {
            await LookAsync(cancellation);
            if (Pending is not { } release)
            {
                return false;
            }

            if (Stopped())
            {
                Set(OwnUpdateStage.Waiting);
                return false;
            }

            Set(OwnUpdateStage.Updating);
            // Not disposed: Play may be cancelling it right now.
            var limited = _background = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limited.CancelAfter(StartLimit);
            try
            {
                await PrepareAsync(release, limited.Token);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                log($"Core Launcher {release.Tag} isn't downloaded yet; it is installed later");
                Set(OwnUpdateStage.Waiting);
                return false;
            }

            return await PutInAsync(release, asked: false, cancellation);
        }
        catch (Exception exception) when (IsFailure(exception, cancellation))
        {
            Fail(exception);
            return false;
        }
        finally
        {
            Leave();
        }
    }

    /// <summary>Play was pressed, or the player wants to go on: the update waits until nothing runs, its download goes on beside.</summary>
    public void GiveWay()
    {
        _background?.Cancel();
        _asked?.Cancel();
    }

    /// <summary>Looks at it again; called about once a second while the launcher is open, and never waits.</summary>
    public void Tick(CancellationToken cancellation)
    {
        // The start looks first: the servers' timer already runs then.
        if (!ByItself || Stage == OwnUpdateStage.Restarting || _checked == DateTimeOffset.MinValue)
        {
            return;
        }

        var now = time.GetUtcNow();
        if (Pending is not { } release)
        {
            if (now - _checked >= CheckEvery && !InUse() && Take())
            {
                _ = WorkAsync(() => LookAsync(cancellation), cancellation);
            }

            return;
        }

        if (Stopped())
        {
            _quietSince = null;
            // The match needs the connection more; the download goes on from there later.
            _background?.Cancel();
            if (Stage is OwnUpdateStage.None)
            {
                Set(OwnUpdateStage.Waiting);
            }

            return;
        }

        _quietSince ??= now;
        if (now - _quietSince < Quiet || !Take())
        {
            return;
        }

        if (_prepared != release.Tag)
        {
            if (Stage is OwnUpdateStage.None)
            {
                Set(OwnUpdateStage.Waiting);
            }

            var background = _background = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            _ = WorkAsync(() => PrepareAsync(release, background.Token), background.Token);
        }
        else
        {
            _ = WorkAsync(() => PutInAsync(release, asked: false, cancellation), cancellation);
        }
    }

    /// <summary>
    /// The player asks for it: also after a failure, and with <paramref name="evenInUse"/> (the player said yes to it) also
    /// while something runs that it ends. False when something does otherwise, or it failed (<see cref="Problem"/>).
    /// </summary>
    public async Task<bool> NowAsync(CancellationToken cancellation, bool evenInUse = false)
    {
        if (!ByItself || updater.Available is not { } release || (!evenInUse && InUse()))
        {
            return false;
        }

        _background?.Cancel();
        for (var tries = 0; !Take(); ++tries)
        {
            if (tries == 50)
            {
                return false;
            }

            await Task.Delay(100, cancellation);
        }

        try
        {
            _failed = null;
            Set(OwnUpdateStage.Updating);
            // Not _background, which Tick cancels while a game runs: here the player said yes to that.
            var asked = _asked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            try
            {
                await PrepareAsync(release, asked.Token);
            }
            catch (OperationCanceledException) when (asked.IsCancellationRequested && !cancellation.IsCancellationRequested)
            {
                Set(OwnUpdateStage.Waiting);
                return false;
            }

            return await PutInAsync(release, asked: true, cancellation, evenInUse);
        }
        catch (Exception exception) when (IsFailure(exception, cancellation))
        {
            Fail(exception);
            return false;
        }
        finally
        {
            Leave();
        }
    }

    private async Task LookAsync(CancellationToken cancellation)
    {
        _checked = time.GetUtcNow();
        try
        {
            await updater.CheckAsync(cancellation);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException || (exception is TaskCanceledException && !cancellation.IsCancellationRequested))
        {
            log($"Couldn't check for a launcher update: {exception.Message}");
        }
    }

    private async Task PrepareAsync(Release release, CancellationToken cancellation)
    {
        _loading = true;
        Percent = null;
        Changed?.Invoke();
        try
        {
            await updater.PrepareAsync(release, null, cancellation, Received);
            _prepared = release.Tag;
        }
        finally
        {
            _loading = false;
            Percent = null;
            Changed?.Invoke();
        }
    }

    private void Received(long bytes, long? size)
    {
        int? percent = size is > 0 ? (int)Math.Clamp(bytes * 100 / size.Value, 0, 100) : null;
        if (percent != Percent)
        {
            Percent = percent;
            Progressed?.Invoke();
        }
    }

    private async Task<bool> PutInAsync(Release release, bool asked, CancellationToken cancellation, bool evenInUse = false)
    {
        // The download took a while: Play may have been pressed since.
        bool Interrupted() => (!evenInUse && InUse()) || (!asked && Occupied?.Invoke() == true);
        if (Interrupted())
        {
            Set(OwnUpdateStage.Waiting);
            return false;
        }

        Set(OwnUpdateStage.Updating);
        if (Shown is { } shown)
        {
            await shown();
            // Seconds later: somebody may have joined a server.
            if (Interrupted())
            {
                Set(OwnUpdateStage.Waiting);
                return false;
            }
        }

        await updater.InstallAsync(release, null, cancellation);
        Set(OwnUpdateStage.Restarting);
        try
        {
            await Restart!(updater.Executable!, release.Tag);
            return true;
        }
        catch (Win32Exception)
        {
            // Windows won't start it: an antivirus holds it.
            LauncherUpdater.Undo(updater.Executable!);
            throw;
        }
    }

    private async Task WorkAsync(Func<Task> work, CancellationToken cancellation)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (IsFailure(exception, cancellation))
        {
            Fail(exception);
        }
        finally
        {
            Leave();
        }
    }

    private bool Stopped() => InUse() || Occupied?.Invoke() == true;

    private static bool IsFailure(Exception exception, CancellationToken cancellation) =>
        exception is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception
        || (exception is OperationCanceledException && !cancellation.IsCancellationRequested);

    private void Fail(Exception exception)
    {
        _prepared = null;
        _failed = updater.Available?.Tag;
        Problem = Explain.Why(exception);
        log($"Launcher update failed: {exception.Message}");
        Set(OwnUpdateStage.Failed);
    }

    private bool Take()
    {
        lock (_gate)
        {
            return !_working && (_working = true);
        }
    }

    private void Leave()
    {
        lock (_gate)
        {
            _working = false;
            _background = null;
            _asked = null;
        }
    }

    private void Set(OwnUpdateStage stage)
    {
        if (Stage != stage)
        {
            Stage = stage;
            Changed?.Invoke();
        }
    }
}
