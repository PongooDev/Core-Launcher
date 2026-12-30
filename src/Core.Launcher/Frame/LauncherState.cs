using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Servers;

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

    bool GameLoading { get; }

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

    /// <summary>A server's last start failed or it crashed, and it isn't ready again, or hosting isn't possible right now.</summary>
    bool ServerFailed { get; }

    /// <summary>A game was closed in the last few minutes.</summary>
    bool JustPlayed { get; }

    /// <summary>This start is the first one of a new version.</summary>
    bool JustUpdated { get; }

    int StreakDays { get; }

    /// <summary>The builds Core supports, in words.</summary>
    string Support { get; }

    /// <summary>Why a friend's backend doesn't take this PC's servers, or empty.</summary>
    string HostingRefusal { get; }

    /// <summary>Why the last look for Core's DLLs failed, or empty once one worked.</summary>
    string UpdateProblem { get; }

    /// <summary>The newest lines of the launcher's own log, where it writes what happens to the backend and the servers too. They hold names and addresses: look for known failures, never show them.</summary>
    IReadOnlyList<string> LauncherLog { get; }
}

public sealed class LauncherState : ILauncherState
{
    private static readonly TimeSpan JustNow = TimeSpan.FromMinutes(15);
    private const int MaxLines = 400;

    private readonly MainViewModel _model;
    private readonly LauncherParts _parts;
    private DateTimeOffset? _gameEnded;

    public LauncherState(MainViewModel model, LauncherParts parts)
    {
        (_model, _parts) = (model, parts);
        // Asked now: showing the news marks it as seen.
        JustUpdated = News.Unseen(parts.Look, model.Host.Updater.Current) is not null;
        parts.Activity.GameEnded += () => _gameEnded = DateTimeOffset.UtcNow;
    }

    public string PlayerName => _model.PlayerName;

    public string? Build => _model.SelectedBuild?.Name;

    public int Changelist => _model.SelectedBuild?.Changelist ?? 0;

    public Version? BuildVersion => Version.TryParse(KnownBuilds.VersionOf(Changelist), out var version) ? version : null;

    public bool OwnBackend => !_model.UsingRemote;

    public bool BackendRunning => _model.BackendRunning;

    public string BackendSummary => _model.BackendSummary;

    public bool CanOpenAdminPanel => _model.CanOpenAdminPanel;

    public bool Hosting => _model.Hosting;

    public string ServersSummary => _model.ServersSummary;

    public bool GameLoading => _parts.Activity.GameLoading;

    public bool GameRunning => _parts.Activity.GameRunning;

    public string Status => _model.Status;

    public bool NeedsFix => _model.HasStatusAction;

    public string FixLabel => _model.StatusActionText;

    public Task FixAsync()
    {
        _model.RunStatusActionCommand.Execute(null);
        return Task.CompletedTask;
    }

    public string Error => _model.Message;

    public bool UpdateAvailable => _model.HasUpdate;

    public bool ServerFailed => _model.HostingRefusal is not null
        || _model.Host.Servers.Slots.Any(slot => slot.State != ServerState.Ready && slot.Failed);

    public bool JustPlayed => _gameEnded is { } ended && DateTimeOffset.UtcNow - ended < JustNow;

    public bool JustUpdated { get; }

    public int StreakDays => _parts.Streak.Days;

    public string Support => KnownBuilds.SupportSummary;

    public string HostingRefusal => _model.HostingRefusal ?? "";

    public string UpdateProblem => _model.Host.Dlls.Problem ?? "";

    public IReadOnlyList<string> LauncherLog => [.. _model.Host.Log.Snapshot().TakeLast(MaxLines)];
}
