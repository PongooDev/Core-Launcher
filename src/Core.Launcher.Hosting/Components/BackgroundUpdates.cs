namespace Core.Launcher.Hosting.Components;

/// <summary>
/// Looks for updates of the DLLs, the backend and the launcher while the launcher stays open, and puts what it installed
/// to use: nothing of it happens while somebody plays. The launcher's own update goes in by <see cref="OwnUpdate"/>.
/// </summary>
public sealed class BackgroundUpdates(TimeProvider time)
{
    /// <summary>About four questions a time: GitHub answers 60 an hour to one internet connection.</summary>
    internal static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(30);

    /// <summary>Nobody has played for this long before the backend or a server restarts: the next match may be a moment away.</summary>
    internal static readonly TimeSpan Quiet = TimeSpan.FromMinutes(1);

    private DateTimeOffset _checked = time.GetUtcNow();
    private DateTimeOffset? _quietSince;
    private Task _work = Task.CompletedTask;

    /// <summary>Whether somebody plays, or a download needs the connection.</summary>
    public required Func<bool> InUse { get; init; }

    /// <summary>Looks for updates and installs them beside what runs.</summary>
    public required Func<Task> Check { get; init; }

    /// <summary>Whether something that runs is older than what is installed.</summary>
    public required Func<bool> Outdated { get; init; }

    /// <summary>Restarts what is older.</summary>
    public required Func<Task> PutIn { get; init; }

    public bool Working => !_work.IsCompleted;

    /// <summary>A check has just started some other way (the start, the player's own): the next one is a while off.</summary>
    public void Checked() => _checked = time.GetUtcNow();

    /// <summary>Called about once a second while the launcher is open; never waits.</summary>
    public void Tick()
    {
        if (Working)
        {
            return;
        }

        var now = time.GetUtcNow();
        if (InUse())
        {
            _quietSince = null;
            return;
        }

        _quietSince ??= now;
        if (now - _quietSince >= Quiet && Outdated())
        {
            _work = PutIn();
        }
        else if (now - _checked >= CheckEvery)
        {
            _checked = now;
            _work = Check();
        }
    }
}
