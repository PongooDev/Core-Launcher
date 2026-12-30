using Core.Launcher.Hosting.Components;

namespace Core.Launcher;

/// <summary>
/// When "Updating Core Launcher" lies over the window: while the update is really being put in, its download included, and
/// never while it only waits for a game or a server. No screen in here, so it can be tested.
/// </summary>
public sealed class UpdateNotice(IUiClock clock)
{
    /// <summary>What people get to read it before the launcher closes.</summary>
    public static readonly TimeSpan Reading = TimeSpan.FromSeconds(2);

    /// <summary>The update doesn't wait longer than this for a window that never shows it.</summary>
    public static readonly TimeSpan Unseen = TimeSpan.FromSeconds(10);

    /// <summary>On a slow line the player may go on before the download is here.</summary>
    public static readonly TimeSpan Slow = TimeSpan.FromSeconds(15);

    private readonly List<IDisposable> _timers = [];
    private TaskCompletionSource? _read;
    private bool _seen;
    private bool _slow;
    private bool _canGiveWay;

    public bool Visible { get; private set; }

    public string Version { get; private set; } = "";

    /// <summary>0 to 100, or null for a bar that just moves.</summary>
    public int? Percent { get; private set; }

    /// <summary>Whether "Not now" is offered.</summary>
    public bool MayLeave => Visible && _slow && _canGiveWay;

    public event Action? Changed;

    public void Follow(OwnUpdate update) => Follow(update.Stage, update.NewVersion, update.Percent, update.CanGiveWay);

    public void Follow(OwnUpdateStage stage, string version, int? percent, bool canGiveWay)
    {
        var visible = stage is OwnUpdateStage.Updating or OwnUpdateStage.Restarting;
        if (!visible && !Visible)
        {
            return;
        }

        if (visible != Visible)
        {
            Visible = visible;
            (_seen, _slow) = (false, false);
            _timers.ForEach(timer => timer.Dispose());
            _timers.Clear();
            _read?.TrySetResult();
            _read = visible ? new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) : null;
            if (visible)
            {
                _timers.Add(clock.After(Unseen, () => _read?.TrySetResult()));
                _timers.Add(clock.After(Slow, () =>
                {
                    _slow = true;
                    Changed?.Invoke();
                }));
            }
        }

        (Version, Percent, _canGiveWay) = (version, percent, canGiveWay);
        Changed?.Invoke();
    }

    /// <summary>It is on the screen: the time to read it begins.</summary>
    public void Seen()
    {
        if (Visible && !_seen)
        {
            _seen = true;
            _timers.Add(clock.After(Reading, () => _read?.TrySetResult()));
        }
    }

    /// <summary>Done once people had the time to read it, or it isn't there any more.</summary>
    public Task ReadAsync() => _read?.Task ?? Task.CompletedTask;
}
