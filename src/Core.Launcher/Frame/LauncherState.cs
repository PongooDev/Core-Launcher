using Core.Launcher.Hosting.Builds;

namespace Core.Launcher;

/// <summary>What the launcher really knows right now, read when asked. No addresses, tokens or passwords.</summary>
public interface ILauncherState
{
    string PlayerName { get; }

    /// <summary>The selected build's name, or null when there is none.</summary>
    string? Build { get; }

    int Changelist { get; }

    /// <summary>The build's version, as 14.60; null when it isn't a build Core knows.</summary>
    Version? BuildVersion { get; }

    bool OwnBackend { get; }

    bool BackendRunning { get; }

    string BackendSummary { get; }

    bool CanOpenAdminPanel { get; }

    bool Hosting { get; }

    string ServersSummary { get; }

    bool GameRunning { get; }

    /// <summary>Home's status line, and whether its button offers a fix rather than Play.</summary>
    string Status { get; }

    bool NeedsFix { get; }

    /// <summary>What the fixing button says; <see cref="FixAsync"/> does it.</summary>
    string FixLabel { get; }

    Task FixAsync();

    /// <summary>The last error shown on Home, or empty.</summary>
    string Error { get; }

    bool UpdateAvailable { get; }

    int StreakDays { get; }

    /// <summary>The builds Core supports, in words.</summary>
    string Support { get; }

    /// <summary>The last lines of the launcher's, the backend's and the servers' logs. They hold names and addresses: look for known failures, never show them.</summary>
    IReadOnlyList<string> NewestLogLines { get; }
}

public sealed class LauncherState(MainViewModel model, LauncherParts parts) : ILauncherState
{
    public string PlayerName => model.PlayerName;

    public string? Build => model.SelectedBuild?.Name;

    public int Changelist => model.SelectedBuild?.Changelist ?? 0;

    public Version? BuildVersion => Version.TryParse(KnownBuilds.VersionOf(Changelist), out var version) ? version : null;

    public bool OwnBackend => !model.UsingRemote;

    public bool BackendRunning => model.BackendRunning;

    public string BackendSummary => model.BackendSummary;

    public bool CanOpenAdminPanel => model.CanOpenAdminPanel;

    public bool Hosting => model.Hosting;

    public string ServersSummary => model.ServersSummary;

    public bool GameRunning => model.AnyClientRunning;

    public string Status => model.Status;

    public bool NeedsFix => model.HasStatusAction;

    public string FixLabel => model.StatusActionText;

    public Task FixAsync()
    {
        model.RunStatusActionCommand.Execute(null);
        return Task.CompletedTask;
    }

    public string Error => model.Message;

    public bool UpdateAvailable => model.HasUpdate;

    public int StreakDays => parts.Streak.Days;

    public string Support => KnownBuilds.SupportSummary;

    public IReadOnlyList<string> NewestLogLines => [.. model.Logs.SelectMany(log => log.Channel.Snapshot().TakeLast(60))];
}
