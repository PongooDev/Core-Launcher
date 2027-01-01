using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Discord;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

public enum LauncherPage
{
    Home,
    Servers,
    Islands,
    Profile,
    Logs,
    Corey,
    Settings,
}

public sealed partial class MainViewModel : ObservableObject
{
    public const string GitHubUrl = "https://github.com/PongooDev/Core-Launcher";
    public const string DiscordUrl = CoreLinks.Discord;

    private const int ActivityLines = 6;
    private const int MaxToasts = 4;
    private static readonly TimeSpan ToastLifetime = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan BuildCheckedAgain = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan BuildSeenAgain = TimeSpan.FromSeconds(5);

    private readonly LauncherHost _host;
    private readonly DispatcherTimer _clock;
    private BuildSettings? _buildCheckedFor;
    private DateTime _buildCheckedAt;
    private string? _buildProblem;
    private readonly DispatcherTimer _hostedRequests;
    private readonly Dictionary<int, ServerState> _lastSlots = [];
    private BackendState? _lastBackend;
    private string? _localHttpsChecked;
    private bool _localHttpsPrompted;
    private string? _firewallChecked;
    private string? _firewallOffered;
    private string? _announcedUpdate;
    private bool _updating;
    private volatile bool _occupied;
    private Action? _statusAction;
    private bool _switchingBuild;
    private bool _refreshQueued;
    internal GameWindows Windows => _windows;

    private readonly GameWindows _windows = new();
    private bool _syncing;

    public MainViewModel(LauncherHost host)
    {
        _host = host;
        Logs.Add(new LogTabViewModel(host.Log));
        Logs.Add(new LogTabViewModel(host.BackendLog));
        SelectedLog = Logs[0];
        PlayerName = host.Settings.PlayerName;
        Password = host.Settings.Password;
        LogWrap = host.Settings.WrapLogLines;
        foreach (var line in host.Log.Snapshot().TakeLast(ActivityLines))
        {
            Activity.Add(ActivityLine.Of(line));
        }

        Islands = new IslandsViewModel(host, Toast);
        Profile = new ProfileTransferViewModel(() => host.Backend.LocalEndpoint, () => host.Settings, Toast, line => host.Log.Write(line));
        _hostedRequests = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background, (_, _) => _ = Profile.CheckHostedAsync(), Dispatcher.CurrentDispatcher);
        _hostedRequests.Start();
        HasActivity = Activity.Count > 0;
        host.Log.LineWritten += (_, line) => Application.Current?.Dispatcher.BeginInvoke(() => AddActivity(line));
        host.Changed += QueueRefresh;
        host.Update.Occupied = () => _occupied;
        _windows.Appeared += Refresh;
        host.ClientFailed += (problem, crash) => _clock?.Dispatcher.BeginInvoke(() => Fail(problem, crash));
        _clock = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher.CurrentDispatcher);
        _clock.Start();
        Refresh();
    }

    public LauncherHost Host => _host;

    /// <summary>Background, music, Corey and the rest around the pages; set by the window.</summary>
    public LauncherParts? Parts { get; set; }

    /// <summary>Opens the top bar's account panel; set by the window.</summary>
    public Action? ShowAccount { get; set; }

    /// <summary>
    /// The once-a-second clock only redraws (uptimes, notes), so it stops while the window is minimized and the launcher
    /// takes nothing from the match running on this PC; the host's own changes still refresh at once.
    /// </summary>
    public void SetMinimized(bool minimized)
    {
        if (minimized)
        {
            _clock.Stop();
            _hostedRequests.Stop();
        }
        else if (!_clock.IsEnabled)
        {
            _clock.Start();
            _hostedRequests.Start();
            _ = Profile.CheckHostedAsync();
            Refresh();
        }
    }

    /// <summary>The Islands page: the player's Creative islands, exported to and imported from files (Core-Launcher #21).</summary>
    public IslandsViewModel Islands { get; }

    /// <summary>The Move profile page: the player's profile taken from a friend's backend or brought there, and the requests of players here.</summary>
    public ProfileTransferViewModel Profile { get; }

    public string Version => $"v{_host.Updater.Current.ToString(3)}";

    /// <summary>The selected build's name, or what stands in until one is added: Home's hero headline.</summary>
    public string BuildTitle => SelectedBuild?.Name ?? "No build selected";

    /// <summary>The first letter of the player name, in Home's account circle.</summary>
    public string AccountInitial => string.IsNullOrWhiteSpace(PlayerName) ? "?" : PlayerName.Trim()[..1].ToUpperInvariant();

    /// <summary>Home's recent activity is shown only when there is some: an empty card says nothing.</summary>
    [ObservableProperty]
    public partial bool HasActivity { get; set; }

    public Func<string, string?>? PickFolder { get; set; }

    /// <summary>Asks for the login of another client: (suggested name, validation returning an error or null) → name, or null when cancelled.</summary>
    public Func<string, Func<string, string?>, (string Login, string? Password)?>? PromptLogin { get; set; }

    /// <summary>
    /// The startup prompt for an untrusted local backend certificate (Core-Launcher #22), set by MainWindow once it can
    /// own a dialog. <see cref="TryPromptLocalHttps"/> calls it once per launch when the backend's current root isn't trusted.
    /// </summary>
    public Func<LocalTrustStatus, Task>? PromptLocalHttps { get; set; }

    /// <summary>
    /// The prompt offering the Windows Firewall rules hosting for other PCs needs (Core-Backend #538), set by MainWindow.
    /// <see cref="TryPromptFirewall"/> calls it when they are missing, once per launch for each set of rules.
    /// </summary>
    public Func<HostingFirewallStatus, Task>? PromptFirewall { get; set; }

    public ObservableCollection<ClientRowViewModel> Clients { get; } = [];

    public ObservableCollection<BuildSettings> Builds { get; } = [];

    /// <summary>The servers hosting Save the World (every server on a build without Battle Royale).</summary>
    public ObservableCollection<ServerRowViewModel> Servers { get; } = [];

    /// <summary>The servers hosting Battle Royale, on a build that has it.</summary>
    public ObservableCollection<ServerRowViewModel> BattleRoyaleServers { get; } = [];

    public ObservableCollection<LogTabViewModel> Logs { get; } = [];

    public ObservableCollection<ActivityLine> Activity { get; } = [];

    public ObservableCollection<ToastViewModel> Toasts { get; } = [];

    /// <summary>Home's "Play on" list: this PC's backend, then each saved friend's.</summary>
    public ObservableCollection<BackendChoice> BackendChoices { get; } = [];

    [ObservableProperty]
    public partial BackendChoice? SelectedBackendChoice { get; set; }

    /// <summary>Playing on a friend's backend: no backend runs here, and servers here host for theirs (Core-Launcher #6).</summary>
    [ObservableProperty]
    public partial bool UsingRemote { get; set; }

    /// <summary>Servers here host for a friend's backend: what that needs on their side.</summary>
    [ObservableProperty]
    public partial string RemoteHostingText { get; set; } = "";

    [ObservableProperty]
    public partial bool RemoteHosting { get; set; }

    /// <summary>The server assets pak is being checked, downloaded or installed, or failed: the Servers page shows it.</summary>
    [ObservableProperty]
    public partial bool AssetsVisible { get; set; }

    /// <summary>"Downloading server assets for 4.0 – 412 MB / 922 MB (45%) · 8.1 MB/s · 1 min left".</summary>
    [ObservableProperty]
    public partial string AssetsText { get; set; } = "";

    /// <summary>0 to 100.</summary>
    [ObservableProperty]
    public partial double AssetsPercent { get; set; }

    /// <summary>The bar just moves: the phase has no fraction.</summary>
    [ObservableProperty]
    public partial bool AssetsIndeterminate { get; set; }

    /// <summary>The server assets download failed: <see cref="AssetsText"/> says why and Retry tries again.</summary>
    [ObservableProperty]
    public partial bool AssetsFailed { get; set; }

    /// <summary>A build's packed exe is being decrypted before launch: Home shows a status panel with a progress bar.</summary>
    [ObservableProperty]
    public partial bool DecryptVisible { get; set; }

    /// <summary>"Decrypting Fortnite 4.0 — Reading the decrypted image".</summary>
    [ObservableProperty]
    public partial string DecryptText { get; set; } = "";

    /// <summary>The friend's backend refused this PC's servers (403), and what to do about it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HostingRefused))]
    public partial string? HostingRefusal { get; set; }

    public bool HostingRefused => HostingRefusal is not null;

    [ObservableProperty]
    public partial string HostingOffText { get; set; } = "";

    /// <summary>The page shown. Settings with unsaved changes asks first, and stays when the player does (<see cref="LeaveSettings"/>).</summary>
    public LauncherPage CurrentPage
    {
        get;
        set
        {
            if (value == field)
            {
                return;
            }

            if (field == LauncherPage.Settings && !LeaveSettings())
            {
                // The clicked nav item's binding reads this again once it has set it, so Settings stays checked.
                return;
            }

            var previous = field;
            field = value;
            OnCurrentPageChanged(previous, value);
            OnPropertyChanged();
        }
    }

    /// <summary>The "Save changes?" question, set by MainWindow.</summary>
    public Func<UnsavedChoice>? AskUnsaved { get; set; }

    /// <summary>Asks about Settings' unsaved changes; false when the player stays on the page.</summary>
    public bool LeaveSettings() => Settings is not { } settings || AskUnsaved is not { } ask || settings.CanLeave(ask);

    [ObservableProperty]
    public partial SettingsViewModel? Settings { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BuildTitle))]
    public partial BuildSettings? SelectedBuild { get; set; }

    [ObservableProperty]
    public partial string BuildDetail { get; set; } = "";

    /// <summary>The engine and changelist, for its tooltip.</summary>
    [ObservableProperty]
    public partial string BuildTip { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccountInitial))]
    public partial string PlayerName { get; set; } = "";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial bool PasswordRequired { get; set; }

    [ObservableProperty]
    public partial string PasswordHint { get; set; } = "Optional (defaults to Core)";

    [ObservableProperty]
    public partial string? RegisterUrl { get; set; }

    [ObservableProperty]
    public partial bool Hosting { get; set; }

    /// <summary>Decrypt Arxan-packed builds (1.9.1+) once, keeping a backup, so Core can hook them; off puts the packed original back.</summary>
    [ObservableProperty]
    public partial bool DecryptPackedBuilds { get; set; }

    [ObservableProperty]
    public partial int Instances { get; set; }

    [ObservableProperty]
    public partial int BattleRoyaleInstances { get; set; }

    /// <summary>The selected build has Battle Royale: the Servers page shows its servers apart from Save the World's.</summary>
    [ObservableProperty]
    public partial bool HasBattleRoyale { get; set; }

    /// <summary>The selected build has Creative (7.00 on, Core-Launcher #20): the Battle Royale servers row says they host it too.</summary>
    [ObservableProperty]
    public partial bool HasCreative { get; set; }

    /// <summary>The selected build plays a playlist on a server of its own (The Combine on 10.40 and later): the page offers to host it.</summary>
    [ObservableProperty]
    public partial bool HasTheCombine { get; set; }

    /// <summary>Host The Combine's own server too (<see cref="ServerSettings.HostTheCombine"/>).</summary>
    [ObservableProperty]
    public partial bool HostTheCombine { get; set; }

    /// <summary>The selected build can run Creative on servers of its own (12.00 and later, CoreV2 #1109): the page offers to host one.</summary>
    [ObservableProperty]
    public partial bool HasCreativeServer { get; set; }

    /// <summary>Host Creative's own server too (<see cref="ServerSettings.HostCreative"/>).</summary>
    [ObservableProperty]
    public partial bool HostCreative { get; set; }

    /// <summary>The selected build plays Party Royale on servers of its own (12.50 and later): the page offers to host one.</summary>
    [ObservableProperty]
    public partial bool HasPartyRoyaleServer { get; set; }

    /// <summary>Host Party Royale's own server too (<see cref="ServerSettings.HostPartyRoyale"/>).</summary>
    [ObservableProperty]
    public partial bool HostPartyRoyale { get; set; }

    /// <summary>The selected build has the Battle Royale map as a Creative island (13.00 and later): the page offers to host it.</summary>
    [ObservableProperty]
    public partial bool HasBattleRoyaleIsland { get; set; }

    /// <summary>Host the Battle Royale island too (<see cref="ServerSettings.HostBattleRoyaleIsland"/>).</summary>
    [ObservableProperty]
    public partial bool HostBattleRoyaleIsland { get; set; }

    /// <summary>The selected build plays the Zero Crisis Finale before the first lobby (16.00, 16.10): the page offers to host it.</summary>
    [ObservableProperty]
    public partial bool HasZeroCrisisFinale { get; set; }

    /// <summary>Host the Zero Crisis Finale's own server too (<see cref="ServerSettings.HostZeroCrisisFinale"/>).</summary>
    [ObservableProperty]
    public partial bool HostZeroCrisisFinale { get; set; }

    /// <summary>Asks whether to turn on the admin panel's Unreleased Creative Islands with the server; set by the window.</summary>
    public Func<bool>? AskUnreleasedIslands { get; set; }

    /// <summary>Some server hosts Battle Royale, the selected build's or another build's extra ones (Core-Launcher #18): the page shows them apart.</summary>
    [ObservableProperty]
    public partial bool ShowsBattleRoyale { get; set; }

    /// <summary>The player's own client (their player name) is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayVisible))]
    [NotifyPropertyChangedFor(nameof(FixVisible))]
    public partial bool ClientRunning { get; set; }

    /// <summary>Home's big button starts the game: hidden while there is something to fix first.</summary>
    public bool PlayVisible => !ClientRunning && (Busy || !HasStatusAction || CanPlayAnyway);

    /// <summary>Home's big button runs the status's fix instead (choose the build folder, install Core-Backend).</summary>
    public bool FixVisible => !ClientRunning && !Busy && HasStatusAction && !CanPlayAnyway;

    /// <summary>The status offers something, but the game can start without it (buying V-Bucks, say): Play stays, with a small button by the status.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayVisible))]
    [NotifyPropertyChangedFor(nameof(FixVisible))]
    public partial bool CanPlayAnyway { get; set; }

    [ObservableProperty]
    public partial bool AnyClientRunning { get; set; }

    /// <summary>A game was started and has no window yet: <see cref="AppActivity.GameLoading"/> for the pages.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayLabel))]
    public partial bool GameLoading { get; set; }

    [ObservableProperty]
    public partial bool CanChangeBuild { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayLabel))]
    [NotifyPropertyChangedFor(nameof(PlayVisible))]
    [NotifyPropertyChangedFor(nameof(FixVisible))]
    public partial bool Busy { get; set; }

    /// <summary>What Play waits for ("Starting the backend"); empty when it waits for nothing.</summary>
    [ObservableProperty]
    public partial string PlayStep { get; set; } = "";

    public string PlayLabel => Busy ? (GameLoading ? "Loading…" : "Starting…") : !ClientRunning ? "Play" : GameLoading ? "Cancel" : "Close game";

    [ObservableProperty]
    public partial string Status { get; set; } = "";

    [ObservableProperty]
    public partial Brush StatusBrush { get; set; } = Brushes.Gray;

    [ObservableProperty]
    public partial string StatusActionText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayVisible))]
    [NotifyPropertyChangedFor(nameof(FixVisible))]
    public partial bool HasStatusAction { get; set; }

    [ObservableProperty]
    public partial string Message { get; set; } = "";

    /// <summary>What went wrong that a report could be about, as Home says it; empty for what the player only has to put right.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailure))]
    public partial string Failure { get; set; } = "";

    public bool HasFailure => Failure.Length > 0;

    private ReportAbout _failureAbout;
    private bool _messageFailed;

    partial void OnMessageChanged(string value) => (_messageFailed, HasFailureLogs, _failureLogs) = (false, false, null);

    /// <summary>The game didn't start or closed at once.</summary>
    private void Fail(string problem)
    {
        Message = problem;
        _messageFailed = problem.Length > 0;
        QueueRefresh();
    }

    [ObservableProperty]
    public partial string ServersSummary { get; set; } = "";

    [ObservableProperty]
    public partial string ServersDetail { get; set; } = "";

    [ObservableProperty]
    public partial Brush ServersBrush { get; set; } = Brushes.Gray;

    /// <summary>The sidebar's one line about hosting: "Hosting is off" or "2 / 2 servers ready".</summary>
    [ObservableProperty]
    public partial string HostingLine { get; set; } = "Hosting is off";

    /// <summary>Players in the matches this PC hosts now; Home's status strip.</summary>
    [ObservableProperty]
    public partial string PlayersSummary { get; set; } = "—";

    /// <summary>At least one server process is up, so "Restart all" has something to restart.</summary>
    [ObservableProperty]
    public partial bool CanRestartServers { get; set; }

    /// <summary>The port-forwarding line under the server steppers; blank until a server is ready.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnyPorts))]
    public partial string PortsHint { get; set; } = "";

    /// <summary>At least one server is ready with a UDP port, so "Copy game ports" has something to copy.</summary>
    public bool HasAnyPorts => PortsHint.Length > 0;

    /// <summary>What the Logs page's filter box holds; LogView shows only matching lines.</summary>
    [ObservableProperty]
    public partial string LogFilter { get; set; } = "";

    /// <summary>Long log lines wrap instead of scrolling sideways; the choice is kept for the next launch.</summary>
    [ObservableProperty]
    public partial bool LogWrap { get; set; }

    partial void OnLogWrapChanged(bool value) => _host.SaveLogWrap(value);

    /// <summary>Home's four readings, as data: the strip is one template over these.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<HomeTile> HomeTiles { get; set; } = [];

    [ObservableProperty]
    public partial string PlayersDetail { get; set; } = "Nobody in a hosted match";

    [ObservableProperty]
    public partial Brush PlayersBrush { get; set; } = Brushes.Gray;

    [ObservableProperty]
    public partial string BackendSummary { get; set; } = "";

    [ObservableProperty]
    public partial string BackendDetail { get; set; } = "";

    /// <summary>Home's backend tile under its value: short enough for the narrowest strip (the full line is its tooltip).</summary>
    [ObservableProperty]
    public partial string BackendTileDetail { get; set; } = "Not running";

    [ObservableProperty]
    public partial Brush BackendBrush { get; set; } = Brushes.Gray;

    [ObservableProperty]
    public partial bool BackendRunning { get; set; }

    [ObservableProperty]
    public partial bool CanOpenAdminPanel { get; set; }

    [ObservableProperty]
    public partial string AdminPanelHint { get; set; } = "";

    [ObservableProperty]
    public partial string DllSummary { get; set; } = "";

    [ObservableProperty]
    public partial string DllDetail { get; set; } = "";

    /// <summary>Home's DLL tile under its value: the release repository, or where a local build's DLLs are.</summary>
    [ObservableProperty]
    public partial string DllTileDetail { get; set; } = "";

    [ObservableProperty]
    public partial Brush DllBrush { get; set; } = Brushes.Gray;

    [ObservableProperty]
    public partial bool CanCheckForUpdates { get; set; }

    /// <summary>The menu's button about the launcher's own update, and all of it when pointed at.</summary>
    [ObservableProperty]
    public partial string UpdateText { get; set; } = "";

    [ObservableProperty]
    public partial string UpdateTip { get; set; } = "";

    [ObservableProperty]
    public partial bool HasUpdate { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTypeCommand))]
    [NotifyCanExecuteChangedFor(nameof(SendServerCommandCommand))]
    public partial LogTabViewModel? SelectedLog { get; set; }

    /// <summary>What is typed under a server's log.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendServerCommandCommand))]
    public partial string ServerCommand { get; set; } = "";

    /// <summary>The Logs page shows the command box on a server's tab.</summary>
    public bool CanTypeCommand => SelectedLog?.Server is not null;

    private readonly List<string> _sentCommands = [];
    private int _sentCommand;

    /// <summary>Up and Down in the command box: earlier commands, as in a terminal.</summary>
    internal void RecallCommand(int step)
    {
        if (_sentCommands.Count == 0)
        {
            return;
        }

        _sentCommand = Math.Clamp(_sentCommand + step, 0, _sentCommands.Count);
        ServerCommand = _sentCommand < _sentCommands.Count ? _sentCommands[_sentCommand] : "";
    }

    private bool CanSendServerCommand => CanTypeCommand && !string.IsNullOrWhiteSpace(ServerCommand);

    /// <summary>Runs the typed command on the selected server, as its host (<see cref="ServerCommands"/>).</summary>
    [RelayCommand(CanExecute = nameof(CanSendServerCommand))]
    private async Task SendServerCommandAsync()
    {
        if (SelectedLog is not { Server: { } instance } log)
        {
            return;
        }

        var command = ServerCommand.Trim();
        var server = _host.Servers.Slots.FirstOrDefault(slot => slot.Instance == instance);
        var problem = server?.ProcessId is { } id ? await ServerCommands.SendAsync(id, command) : "This server isn't running";
        if (problem is not null)
        {
            log.Channel.Write($"(launcher) {problem}");
            return;
        }

        _sentCommands.Remove(command);
        _sentCommands.Add(command);
        _sentCommand = _sentCommands.Count;
        ServerCommand = "";
    }

    private void QueueRefresh()
    {
        if (_refreshQueued)
        {
            return;
        }

        _refreshQueued = true;
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _refreshQueued = false;
            Refresh();
        });
    }

    private void Refresh()
    {
        PlayStep = _host.PlayStep ?? "";
        _syncing = true;
        try
        {
            var settings = _host.Settings;
            if (!Builds.SequenceEqual(settings.Builds))
            {
                Builds.Clear();
                foreach (var build in settings.Builds)
                {
                    Builds.Add(build);
                }
            }

            SelectedBuild = settings.FindSelectedBuild();
            var disk = LookAtBuild(SelectedBuild);
            BuildDetail = SelectedBuild is not { } selected ? "Pick the Fortnite folder to add it"
                : disk is { HasExecutable: false } ? (disk.HasFolder ? "The game's exe is missing" : "Build folder not found")
                : string.Join(" · ", new[]
                {
                    KnownBuilds.VersionOf(selected.Changelist) is { } version && PresenceText.Season(version) is { } season ? season
                        : selected.Changelist > 0 ? $"CL {selected.Changelist}" : null,
                    KnownBuilds.SupportOf(selected.Changelist) switch
                    {
                        BuildSupport.Full => null,
                        BuildSupport.InProgress => KnownBuilds.InProgressNote,
                        _ => settings.AllowUnsupportedBuilds ? "unsupported, may not work" : "not supported yet",
                    },
                }.Where(part => part is not null));
            BuildTip = SelectedBuild is null ? "" : string.Join(" · ", new[]
            {
                disk?.Engine,
                SelectedBuild.Changelist > 0 ? $"CL {SelectedBuild.Changelist}" : null,
                SelectedBuild.Path,
            }.Where(part => !string.IsNullOrEmpty(part)));
            Hosting = _host.Servers.Enabled;
            Instances = settings.Servers.Instances;
            BattleRoyaleInstances = settings.Servers.BattleRoyaleInstances;
            HasBattleRoyale = _host.BuildHasBattleRoyale;
            HasCreative = _host.BuildHasCreative;
            ShowsBattleRoyale = _host.AnyBattleRoyale;
            var playlistServers = _host.BuildPlaylistServers;
            HasTheCombine = playlistServers.Contains(KnownBuilds.TheCombine);
            HostTheCombine = settings.Servers.HostTheCombine;
            HasCreativeServer = playlistServers.Contains(KnownBuilds.Creative);
            HostCreative = settings.Servers.HostCreative;
            HasPartyRoyaleServer = playlistServers.Contains(KnownBuilds.PartyRoyale);
            HostPartyRoyale = settings.Servers.HostPartyRoyale;
            HasBattleRoyaleIsland = playlistServers.Contains(KnownBuilds.BattleRoyaleIsland);
            HostBattleRoyaleIsland = settings.Servers.HostBattleRoyaleIsland;
            HasZeroCrisisFinale = playlistServers.Contains(KnownBuilds.ZeroCrisisFinale);
            HostZeroCrisisFinale = settings.Servers.HostZeroCrisisFinale;
            UsingRemote = settings.Backend.UseRemote;
            HostingOffText = UsingRemote
                ? $"You're playing on {_host.BackendDescription}. Turn on hosting to run matches for it from this PC: your friend adds this PC's public IP under Settings → Trusted Hosting IPs in their admin panel first."
                : "Matches on your own backend need a game server: turn this on, alone or with friends. Each one is a whole game process and takes about 2 GB of memory.";
            RemoteHostingText = UsingRemote
                ? $"Hosting for {_host.BackendDescription} as {_host.ServerLogin(1)}, {_host.ServerLogin(2)}, ... Your friend needs remote access on (admin panel → Friends) and this PC's public IP under Settings → Trusted Hosting IPs in their admin panel. Players are sent to this PC's IP: for players on the internet, forward UDP 7777 and 15000 and up here."
                : "";
            RefreshBackendChoices(settings.Backend);
            ClientRunning = _host.ClientFor(settings.PlayerName) is not null;
            RefreshClients();
            // Only while a game is being started; what already runs is asked about (SwitchBuildAsync).
            CanChangeBuild = _host.PlayStep is null;
            CanCheckForUpdates = !_host.CheckingForUpdates;
            OnPropertyChanged(nameof(PlayLabel));

            DecryptPackedBuilds = settings.DecryptPackedBuilds;
            var decryption = _host.Decryption;
            DecryptVisible = decryption.Running;
            DecryptText = decryption.Describe();

            RefreshServers();
            RefreshBackend();
            RefreshDlls(settings);
            RefreshUpdate();
            RefreshLocalHttps(settings);
            RefreshFirewall(settings);
            CheckBuild();
            RefreshStatus(settings, disk);
            RefreshHomeTiles();
            HasActivity = Activity.Count > 0;
            TryPromptLocalHttps();
            TryPromptFirewall();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void RefreshClients()
    {
        var clients = _host.Clients;
        AnyClientRunning = clients.Count > 0;
        _windows.Follow(PlayStep.Length > 0, [.. clients.Select(client => client.Game.Id)]);
        foreach (var client in clients)
        {
            if (_windows.IsShown(client.Game.Id) && !client.Game.HasWindow)
            {
                _host.NoteWindow(client);
            }
        }

        GameLoading = _windows.Loading;
        Parts?.Activity.SetGame(_windows.Loading, _windows.Playing);
        while (Clients.Count > clients.Count)
        {
            Clients.RemoveAt(Clients.Count - 1);
        }

        for (var index = 0; index < clients.Count; ++index)
        {
            if (index == Clients.Count)
            {
                Clients.Add(new ClientRowViewModel(_host, ShowClientLog));
            }

            Clients[index].Update(clients[index]);
            EnsureLog(_host.ClientLog(clients[index].Login));
        }
    }

    private void RefreshServers()
    {
        var slots = _host.Servers.Slots;
        SyncServerRows(Servers, slots.Where(slot => !_host.HostsBattleRoyale(slot)).ToList(), false);
        SyncServerRows(BattleRoyaleServers, slots.Where(slot => _host.HostsBattleRoyale(slot)).ToList(), true);
        RefreshPorts();

        foreach (var slot in slots)
        {
            EnsureServerLog(slot.Instance);

            var name = ServerName(slot);
            var crashed = NoteCrash(slot, name);
            WatchServer(slot, name, crashed);
            _lastSlots.TryGetValue(slot.Instance, out var previous);
            if (slot.State == ServerState.Ready && previous != ServerState.Ready)
            {
                Toast($"{name} is ready{(slot.Ports.Count > 0 ? $" on UDP {slot.Ports[0]}" : "")}", "GoodBrush");
                Parts?.Corey.Tell(CoreyNews.ServerReady);
            }
            else if (previous == ServerState.Ready && slot.State != ServerState.Ready && !slot.Recovering && !crashed && _host.Servers.Enabled)
            {
                Toast($"{name} stopped; it will restart", "BusyBrush");
            }

            _lastSlots[slot.Instance] = slot.State;
        }

        var refusal = _host.Servers.Enabled ? _host.HostingRefusal : null;
        if (refusal is not null && HostingRefusal is null)
        {
            Toast(refusal, "BadBrush");
            Parts?.Corey.Tell(CoreyNews.Failed);
        }

        HostingRefusal = refusal;
        RemoteHosting = UsingRemote && _host.Servers.Enabled;
        var assets = _host.ServerAssets.Progress;
        AssetsVisible = _host.Servers.Enabled && assets.Visible;
        AssetsFailed = assets.Phase == ServerAssetsPhase.Failed;
        AssetsText = assets.Describe();
        AssetsPercent = assets.Percent;
        AssetsIndeterminate = !assets.HasFraction && assets.Active;
        var ready = slots.Count(slot => slot.State == ServerState.Ready);
        CanRestartServers = slots.Any(slot => slot.ProcessId is not null || slot.Held);
        ServersSummary = _host.Servers.Enabled ? $"{ready} / {slots.Count} ready" : "Off";
        ServersDetail = !_host.Servers.Enabled ? "Turn it on in Servers"
            : refusal is not null ? $"Refused by {_host.BackendDescription}: this PC's IP isn't one of its Trusted Hosting IPs"
            : Booting(slots) is { } booting ? booting
            : slots.FirstOrDefault(slot => slot.ProcessId is null) is { } waiting ? Capitalize(waiting.Note)
            : "All servers are up";
        ServersBrush = Brush(!_host.Servers.Enabled ? "IdleBrush" : slots.Count > 0 && ready == slots.Count ? "GoodBrush" : "BusyBrush");
        HostingLine = _host.Servers.Enabled ? $"{ready} / {slots.Count} servers ready" : "Hosting is off";
        var inMatches = slots.Where(slot => slot.State == ServerState.Ready).Sum(slot => _host.ServerPlayers(slot)?.Current ?? 0);
        PlayersSummary = !_host.Servers.Enabled ? "—" : inMatches == 1 ? "1 player" : $"{inMatches} players";
        PlayersDetail = !_host.Servers.Enabled ? "No hosted matches" : inMatches == 0 ? "Nobody in a hosted match" : "In the matches this PC hosts";
        PlayersBrush = Brush(!_host.Servers.Enabled ? "IdleBrush" : inMatches > 0 ? "GoodBrush" : "IdleBrush");
    }

    /// <summary>What the chosen build's folder looked like at the last look.</summary>
    private sealed record BuildOnDisk(string Path, string Executable, bool HasFolder, bool HasExecutable, string? Engine)
    {
        public static BuildOnDisk Of(string path, string executable) =>
            new(path, executable, Directory.Exists(path), File.Exists(executable), BuildVersion.Read(path)?.Engine);
    }

    private BuildOnDisk? _disk;
    private long _diskSeenAt;
    private bool _diskAsked;

    /// <summary>
    /// The last look at the build's folder, and starts the next one now and then, off the window's thread: a sleeping disk
    /// held the window up for seconds. Null until the first answer; nothing is said against the build then.
    /// </summary>
    private BuildOnDisk? LookAtBuild(BuildSettings? build)
    {
        if (build is null)
        {
            return null;
        }

        var known = _disk is { } disk && disk.Path == build.Path && disk.Executable == build.ExecutablePath ? disk : null;
        if (!_diskAsked && (known is null || Stopwatch.GetElapsedTime(_diskSeenAt) >= BuildSeenAgain))
        {
            AskDisk(build.Path, build.ExecutablePath);
        }

        return known;
    }

    private async void AskDisk(string path, string executable)
    {
        _diskAsked = true;
        var seen = await Task.Run(() => BuildOnDisk.Of(path, executable));
        (_diskAsked, _diskSeenAt) = (false, Stopwatch.GetTimestamp());
        if (seen != _disk)
        {
            _disk = seen;
            QueueRefresh();
        }
    }

    /// <summary>
    /// Looks for a damaged or incomplete copy (<see cref="BuildCheck"/>) once per saved settings, off the window's thread (a
    /// sleeping disk takes seconds to answer), and again now and then while there is one, as the player may be putting it right.
    /// </summary>
    private async void CheckBuild()
    {
        var build = SelectedBuild;
        if (ReferenceEquals(build, _buildCheckedFor) && (_buildProblem is null || DateTime.UtcNow - _buildCheckedAt < BuildCheckedAgain))
        {
            return;
        }

        if (!ReferenceEquals(build, _buildCheckedFor))
        {
            _buildProblem = null;
        }

        _buildCheckedFor = build;
        _buildCheckedAt = DateTime.UtcNow;
        var problem = build is null ? null : await Task.Run(() => BuildCheck.Problem(build));
        if (ReferenceEquals(build, _buildCheckedFor) && problem != _buildProblem)
        {
            _buildProblem = problem;
            QueueRefresh();
        }
    }

    /// <summary>What the servers that aren't ready yet are doing; null when none boots.</summary>
    internal static string? Booting(IReadOnlyList<ServerSlotView> slots)
    {
        string? Say(ServerState state, string one, string several)
        {
            var instances = slots.Where(slot => slot.State == state).Select(slot => slot.Instance).ToList();
            return instances.Count == 0 ? null : $"{ServerPool.Names(instances)} {(instances.Count == 1 ? one : several)}";
        }

        return Say(ServerState.Starting, "is booting", "are booting")
            ?? Say(ServerState.Registering, "is almost ready", "are almost ready");
    }

    private void RefreshBackend()
    {
        var backend = _host.Backend;
        Settings?.RemoteAdmin.FollowBackend();
        BackendRunning = backend.Running;
        if (Profile.OwnMissing && CurrentPage == LauncherPage.Profile && backend.LocalEndpoint is not null)
        {
            _ = Profile.ShowOwnAsync();
        }

        RegisterUrl = _host.RegisterUrl;
        CanOpenAdminPanel = backend.AdminPanelUrl is not null;
        AdminPanelHint = (backend.AdminPanelUrl, _host.Settings.Backend.UseRemote) switch
        {
            ({ } url, true) => $"Open your friend's admin panel ({url}). It asks for the sign-in they gave you, and opens only if they turned it on",
            ({ } url, false) => $"Open Core-Backend's admin panel ({url})",
            (null, true) => "Your friend's admin panel opens once their backend answers",
            _ => "The admin panel opens once Core-Backend is running",
        };
        var remote = _host.Settings.Backend.UseRemote;
        (BackendSummary, BackendBrush) = (remote, backend.State) switch
        {
            (true, BackendState.Ready) => ("Connected", Brush("GoodBrush")),
            (true, BackendState.Starting) => ("Connecting…", Brush("BusyBrush")),
            (_, BackendState.Ready) => ("Running", Brush("GoodBrush")),
            (_, BackendState.Starting) => ("Starting…", Brush("BusyBrush")),
            (_, BackendState.Restarting) => ("Restarting…", Brush("BusyBrush")),
            (_, BackendState.Unreachable) => ("Not reachable", Brush("BadBrush")),
            (_, BackendState.Failed) => ("Needs attention", Brush("BadBrush")),
            _ => (_host.CheckingForUpdates ? "Installing…" : "Stopped", Brush(_host.CheckingForUpdates ? "BusyBrush" : "IdleBrush")),
        };
        // Both lines name the backend's version and commit, from the same /core/api/status (BackendHost reads the local
        // one once each time it is ready).
        BackendDetail = remote
            ? backend.RemoteStatus?.Version is { } version ? $"{_host.BackendDescription} · Core-Backend {version}{CommitSuffix(backend.RemoteStatus.Commit)}" : _host.BackendDescription
            : backend.State == BackendState.Ready
            ? $"Port {backend.Port} · {(backend.LocalStatus?.Version is { } local ? $"Core-Backend {local}{CommitSuffix(backend.LocalStatus.Commit)}" : _host.BackendDescription)}"
            : _host.BackendDescription;
        BackendTileDetail = remote
            ? backend.State == BackendState.Ready ? "Connected" : BackendSummary
            : backend.State == BackendState.Ready ? $"Port {backend.Port}"
            : backend.State == BackendState.Failed ? "Needs attention"
            : _host.CheckingForUpdates ? "Installing" : "Start it in Settings";

        if (_lastBackend is { } previous && previous != backend.State)
        {
            if (backend.State == BackendState.Ready)
            {
                Toast(remote ? $"Connected to {_host.BackendDescription}" : "Core-Backend is running", "GoodBrush");
                _ = UpdateAuthRequirementsAsync();
            }
            else if (backend.State is BackendState.Failed or BackendState.Unreachable)
            {
                Toast($"Core-Backend: {backend.Error}", "BadBrush");
                if (remote || !backend.OwnFault || !TellProblem(Problems.Backend(backend.Error ?? "", Around(null))))
                {
                    Parts?.Corey.Tell(CoreyNews.Failed);
                }
            }
        }

        _lastBackend = backend.State;
    }

    private static string CommitSuffix(string? commit) => string.IsNullOrWhiteSpace(commit) ? "" : $" ({commit})";

    private void RefreshDlls(LauncherSettings settings)
    {
        DllTileDetail = settings.Dlls.Source == DllSource.Local ? "This PC" : settings.Dlls.Repository;
        if (settings.Dlls.Source == DllSource.Local)
        {
            DllSummary = "Local folder";
            DllDetail = settings.Dlls.LocalFolder.Length > 0 ? settings.Dlls.LocalFolder : "No folder set";
            DllBrush = Brush(Directory.Exists(settings.Dlls.LocalFolder) ? "GoodBrush" : "BadBrush");
            return;
        }

        DllSummary = _host.CheckingForUpdates && _host.Dlls.ReleaseTag is null ? "Checking…" : _host.Dlls.ReleaseTag ?? "Not downloaded";
        DllDetail = _host.Dlls.ReleaseTag is null ? _host.Dlls.Problem ?? $"No {settings.Dlls.Repository} release found yet" : $"{settings.Dlls.Repository} release";
        DllBrush = Brush(_host.Dlls.ReleaseTag is null ? "BusyBrush" : "GoodBrush");
    }

    private void RefreshUpdate()
    {
        var update = _host.Updater.Available;
        HasUpdate = update is not null;
        var own = _host.Update;
        var updating = own.Stage is OwnUpdateStage.Updating or OwnUpdateStage.Restarting;
        if (updating != _updating)
        {
            _updating = updating;
            Parts?.Corey.Tell(updating ? CoreyNews.Updating : CoreyNews.UpdateDone);
        }

        UpdateTip = update is null ? "" : own.ByItself ? own.Text : $"Core Launcher {update.Tag} is available on GitHub.";
        UpdateText = own.ByItself ? own.ShortText : UpdateTip;
        UpdateLauncherCommand.NotifyCanExecuteChanged();
        // The page or a question the restart would close; asked only while there is something to put in.
        _occupied = update is not null && (Settings?.HasUnsavedChanges == true || ComponentDispatcher.IsThreadModal || Profile.Busy || Islands.Loading);
        var announce = update is null || own.Stage == OwnUpdateStage.None && own.ByItself ? null : UpdateTip;
        if (announce is not null && _announcedUpdate != announce)
        {
            _announcedUpdate = announce;
            Toast(announce, own.Stage == OwnUpdateStage.Failed ? "BusyBrush" : "AccentBrush");
        }
    }

    /// <summary>
    /// Checks the local backend's https trust again (<see cref="LauncherHost.CheckLocalHttpsAsync"/>) once the selected
    /// build or this PC's ready backend changes: what the status line says about buying V-Bucks on 7.00 and later.
    /// </summary>
    private void RefreshLocalHttps(LauncherSettings settings)
    {
        var key = $"{settings.FindSelectedBuild()?.Changelist}|{_host.Backend.LocalEndpoint?.Port}";
        if (key != _localHttpsChecked)
        {
            _localHttpsChecked = key;
            _ = _host.CheckLocalHttpsAsync();
        }
    }

    /// <summary>
    /// Shows the local-https prompt once, after the backend is up and its current root is untrusted or outdated
    /// (Core-Launcher #22). The prompt can trust it, or turn this off with "Don't ask again". Never for a friend's
    /// backend, and never while the setting is off.
    /// </summary>
    public void TryPromptLocalHttps()
    {
        if (_host.Update.Stage is OwnUpdateStage.Updating or OwnUpdateStage.Restarting || _localHttpsPrompted || PromptLocalHttps is not { } prompt || !LocalHttpsPromptPolicy.ShouldPrompt(_host.Settings, _host.LocalHttps))
        {
            return;
        }

        _localHttpsPrompted = true;
        _ = AskLocalHttpsAsync(prompt, _host.LocalHttps!);
    }

    /// <summary>
    /// Checks again which firewall rules hosting needs and whether Windows has them (<see cref="LauncherHost.CheckFirewallAsync"/>)
    /// when something that decides them changes: hosting on or off, whose backend, the number of servers, the backend
    /// becoming ready or saying its remote access changed. Not before this PC's backend is ready, as only then has it
    /// said whether remote access is on.
    /// </summary>
    private void RefreshFirewall(LauncherSettings settings)
    {
        var backend = _host.Backend;
        if (!settings.Backend.UseRemote && backend.State != BackendState.Ready)
        {
            return;
        }

        var key = $"{settings.Servers.Enabled}|{settings.Backend.UseRemote}|{settings.Backend.Source}|{backend.Port}|{backend.RemoteAccess}|{ServerPlan.For(settings).Count}";
        if (key != _firewallChecked)
        {
            _firewallChecked = key;
            _ = CheckFirewallAsync();
        }
    }

    private async Task CheckFirewallAsync()
    {
        try
        {
            await _host.CheckFirewallAsync();
        }
        catch (Exception exception)
        {
            _host.Log.Write($"Firewall check failed: {exception}");
        }
    }

    /// <summary>
    /// Offers the firewall rules hosting for other PCs needs when Windows lacks them (<see cref="HostingFirewall.ShouldOffer"/>):
    /// the prompt says which ports and why and opens them only if the player agrees. Never while the setting is off.
    /// </summary>
    public void TryPromptFirewall()
    {
        var status = _host.Firewall;
        if (_host.Update.Stage is OwnUpdateStage.Updating or OwnUpdateStage.Restarting || PromptFirewall is not { } prompt || !HostingFirewall.ShouldOffer(_host.Settings.AskToOpenFirewall, status, _firewallOffered))
        {
            return;
        }

        _firewallOffered = status!.Plan.Key;
        _ = AskFirewallAsync(prompt, status);
    }

    private async Task AskFirewallAsync(Func<HostingFirewallStatus, Task> prompt, HostingFirewallStatus status)
    {
        try
        {
            await Task.Yield();
            await prompt(status);
        }
        catch (Exception exception)
        {
            _host.Log.Write($"Firewall prompt failed: {exception}");
        }
    }

    private async Task AskLocalHttpsAsync(Func<LocalTrustStatus, Task> prompt, LocalTrustStatus status)
    {
        try
        {
            // The modal prompt opens after Refresh() returns, not inside it (TryPromptLocalHttps runs from Refresh).
            await Task.Yield();
            await prompt(status);
        }
        catch (Exception exception)
        {
            _host.Log.Write($"Local https prompt failed: {exception}");
        }
    }

    /// <summary>One plain sentence about whether the player can play, with the one thing that fixes it when not.</summary>
    private void RefreshStatus(LauncherSettings settings, BuildOnDisk? disk)
    {
        var backend = _host.Backend;
        var build = settings.FindSelectedBuild();
        Action? action = null;
        var actionText = "";
        string text;
        string brush;

        if (GameLoading)
        {
            (text, brush) = (GameWindows.LoadingText, "BusyBrush");
        }
        else if (_host.Clients is { Count: > 0 } clients)
        {
            (text, brush) = (clients.Count == 1
                ? $"Playing as {clients[0].Login} · {Elapsed(clients[0].Game.StartedAt)}"
                : $"{clients.Count} clients playing: {string.Join(", ", clients.Select(client => client.Login))}", "GoodBrush");
        }
        else if (build is null)
        {
            (text, brush) = ("Add your Fortnite build to play", "BusyBrush");
            (actionText, action) = ("Choose build folder", ChooseBuildFolder);
        }
        else if (disk is { HasExecutable: false })
        {
            (text, brush) = (disk.HasFolder ? BuildCheck.ExecutableMissing(build) : $"The {build.Name} folder can't be found", "BadBrush");
            (actionText, action) = ("Choose build folder", ChooseBuildFolder);
        }
        else if (!KnownBuilds.CanPlay(build))
        {
            (text, brush) = (KnownBuilds.NotSupported(build, settings.AllowUnsupportedBuilds), "BusyBrush");
            (actionText, action) = ("Choose another build", ChooseBuildFolder);
        }
        else if (settings.Backend.UseRemote && backend.State is BackendState.Failed or BackendState.Unreachable)
        {
            (text, brush) = (backend.Error ?? $"{_host.BackendDescription} isn't reachable", "BadBrush");
            (actionText, action) = backend.State == BackendState.Failed
                ? ("Change address", () => OpenSettingsTab("2"))
                : ("Use my own backend", new Action(UseOwnBackend));
        }
        else if (settings.Backend.UseRemote && backend.State != BackendState.Ready)
        {
            (text, brush) = ($"Connecting to {_host.BackendDescription}…", "BusyBrush");
        }
        else if (backend.State == BackendState.Failed && backend.Error is { } error)
        {
            (text, brush) = (error, "BadBrush");
            if (error.Contains("already in use", StringComparison.Ordinal))
            {
                text = _host.Backend.PortHolder is { } holder
                    ? $"{holder} is using port {_host.Backend.Target.Port}, maybe a Core-Backend you started yourself"
                    : $"Another program is using port {_host.Backend.Target.Port}, maybe a Core-Backend you started yourself";
                (actionText, action) = ("Use the running backend", UseRunningBackend);
            }
            else if (error.Contains("Choose another port", StringComparison.Ordinal))
            {
                (actionText, action) = ("Change port", () =>
                {
                    OpenSettingsTab("2");
                    Settings?.ShowAdvanced = true;
                });
            }
            else if (error.Contains("isn't installed", StringComparison.Ordinal))
            {
                (actionText, action) = ("Install Core-Backend", () => _host.CheckForUpdates(startBackend: true));
            }
            else
            {
                (actionText, action) = ("Try again", () => _ = _host.RestartBackendAsync());
            }
        }
        else if (backend.State == BackendState.Unreachable)
        {
            (text, brush) = (backend.Error ?? "Core-Backend isn't reachable", "BadBrush");
            (actionText, action) = ("Let the launcher run it", UseManagedBackend);
        }
        else if (_host.CheckingForUpdates)
        {
            (text, brush) = ("Checking for updates…", "BusyBrush");
        }
        else if (backend.State != BackendState.Ready)
        {
            (text, brush) = (backend.State == BackendState.Restarting && backend.Error is { } stopped ? stopped : "Starting Core-Backend…", "BusyBrush");
        }
        else if (settings.Dlls.Source == DllSource.Release && _host.Dlls.ReleaseTag is null)
        {
            (text, brush) = (_host.Dlls.Problem is { } why ? $"The Core DLLs couldn't be downloaded: {why}" : "Waiting for the Core DLLs: no release found yet", "BusyBrush");
            (actionText, action) = ("Check again", () => _host.CheckForUpdates());
        }
        else if (PlayerName.Trim().Length == 0)
        {
            (text, brush) = ("Enter a player name to play", "BusyBrush");
            (actionText, action) = ("Enter your name", () => ShowAccount?.Invoke());
        }
        else if (_buildProblem is { } problem)
        {
            (text, brush) = (problem, "BusyBrush");
        }
        else if (KnownBuilds.OlderBackend(build, backend.Status, settings.Backend.UseRemote) is { } older)
        {
            (text, brush) = ($"Ready to play · {older}", "BusyBrush");
        }
        else if (settings.Backend.UseRemote)
        {
            (text, brush) = ($"Ready to play on {_host.BackendDescription}", "GoodBrush");
        }
        else if (_host.Servers.Enabled && !_host.Servers.Slots.Any(slot => slot.State == ServerState.Ready))
        {
            (text, brush) = ("Ready to play · servers are starting", "GoodBrush");
        }
        else if (_host.LocalHttps?.State is LocalTrustState.NotTrusted or LocalTrustState.Outdated)
        {
            // From 7.00 the Store's purchase page opens at https://127.0.0.1 and only loads once Windows trusts the
            // backend's own root; the game only says "PageLoadFail" (Core-Backend #377).
            (text, brush) = ("Ready to play · to buy V-Bucks in this build, trust your backend's certificate", "GoodBrush");
            (actionText, action) = ("Trust it", () => OpenSettingsTab("2"));
        }
        else if (_host.LocalHttps?.State == LocalTrustState.NoHttps)
        {
            (text, brush) = ("Ready to play · buying V-Bucks in this build needs a Core-Backend with https", "GoodBrush");
            (actionText, action) = ("Restart the backend", () => _ = _host.RestartBackendAsync());
        }
        else
        {
            (text, brush) = ("Ready to play", "GoodBrush");
        }

        Status = text;
        StatusBrush = Brush(brush);
        // A friend's backend that doesn't answer is for the friend, and a port in use has its own button.
        var backendFailed = !settings.Backend.UseRemote && backend.State == BackendState.Failed && actionText is "Install Core-Backend" or "Try again";
        _failureAbout = HasFailureLogs ? ReportAbout.Game : _messageFailed || actionText == "Install Core-Backend" ? ReportAbout.Launcher : ReportAbout.Backend;
        Failure = _messageFailed ? Message : backendFailed ? text : "";
        StatusActionText = actionText;
        CanPlayAnyway = action is not null && brush == "GoodBrush";
        HasStatusAction = action is not null;
        _statusAction = action;
    }

    private void EnsureServerLog(int instance) => EnsureLog(_host.ServerLog(instance), instance);

    private void EnsureLog(LogChannel channel, int? server = null)
    {
        if (Logs.All(tab => tab.Channel != channel))
        {
            Logs.Add(new LogTabViewModel(channel, server));
        }
    }

    private void ShowClientLog(string login)
    {
        var channel = _host.ClientLog(login);
        SelectedLog = Logs.FirstOrDefault(tab => tab.Channel == channel) ?? SelectedLog;
        CurrentPage = LauncherPage.Logs;
    }

    private void ShowServerLog(int instance)
    {
        var channel = _host.ServerLog(instance);
        SelectedLog = Logs.FirstOrDefault(tab => tab.Channel == channel) ?? SelectedLog;
        CurrentPage = LauncherPage.Logs;
    }

    private void AddActivity(string line)
    {
        Activity.Add(ActivityLine.Of(line));
        while (Activity.Count > ActivityLines)
        {
            Activity.RemoveAt(0);
        }

        HasActivity = Activity.Count > 0;
    }

    private void Toast(string text, string brush) => Toast(text, brush, ToastLifetime);

    private void Toast(string text, string brush, TimeSpan lifetime)
    {
        var toast = new ToastViewModel(text, Brush(brush));
        Toasts.Add(toast);
        while (Toasts.Count > MaxToasts)
        {
            Toasts.RemoveAt(0);
        }

        var timer = new DispatcherTimer { Interval = lifetime };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Toasts.Remove(toast);
        };
        timer.Start();
    }

    private void OnCurrentPageChanged(LauncherPage oldValue, LauncherPage newValue)
    {
        Settings = newValue == LauncherPage.Settings ? new SettingsViewModel(_host, OnSettingsFinished) : null;
        if (newValue == LauncherPage.Islands)
        {
            _ = Islands.RefreshAsync();
        }

        if (newValue == LauncherPage.Profile)
        {
            _ = Profile.OpenAsync();
        }

        if (oldValue == LauncherPage.Settings)
        {
            // Settings → Backend → Local https may have trusted or removed the backend's root.
            _ = _host.CheckLocalHttpsAsync();
        }
    }

    private void OnSettingsFinished(bool saved)
    {
        Toast(saved ? "Settings saved" : "Changes discarded", saved ? "GoodBrush" : "IdleBrush");
        if (saved && SelectedBuild?.Name != _host.Settings.SelectedBuild && _host.Settings.FindSelectedBuild() is { } chosen && _host.ServersElsewhere() is { Count: > 0 } elsewhere)
        {
            Toast(ServerTexts.StillRuns(elsewhere.Count, chosen.Name), "BusyBrush", TimeSpan.FromSeconds(12));
        }

        Settings = new SettingsViewModel(_host, OnSettingsFinished);
        PlayerName = _host.Settings.PlayerName;
        Password = _host.Settings.Password;
        Refresh();
    }

    partial void OnSelectedBuildChanged(BuildSettings? value)
    {
        if (_syncing || value is null || value.Name == _host.Settings.SelectedBuild)
        {
            return;
        }

        if (_host.GamesRunning)
        {
            // Not from inside the list's own change: the question is a window.
            Application.Current?.Dispatcher.BeginInvoke(() => SwitchBuildAsync(value.Name));
            return;
        }

        SaveBuild(value.Name);
    }

    private bool SaveBuild(string name)
    {
        var updated = SettingsStore.Clone(_host.Settings);
        updated.SelectedBuild = name;
        return Save(updated);
    }

    /// <summary>Another build while a game or servers run: asks, ends the game, and the servers start again on that build.</summary>
    private async Task SwitchBuildAsync(string name)
    {
        if (_switchingBuild)
        {
            return;
        }

        _switchingBuild = true;
        try
        {
            var (game, servers) = (_host.Clients.Count > 0, _host.Servers.Slots.Any(slot => slot.ProcessId is not null));
            if ((game || servers) && !MessageDialog.Ask(Application.Current.MainWindow, $"Switch to {name}?", SwitchText(name, game, servers), "Stop and switch", "Cancel", "Warning"))
            {
                return;
            }

            await _host.StopClientsAsync();
            if (_host.Settings.Builds.Any(build => build.Name == name) && SaveBuild(name))
            {
                _host.MoveServersToTheirBuild();
            }
        }
        finally
        {
            _switchingBuild = false;
            // Shows the build that is really chosen again after a Cancel.
            QueueRefresh();
        }
    }

    internal static string SwitchText(string name, bool game, bool servers) =>
        $"This stops {(game && servers ? "your game and your servers" : game ? "your game" : "your servers")}, and any match on {(servers ? "them" : "it")} ends."
        + (servers ? $"\n\nYour servers start again on {name}." : "");

    private void RefreshBackendChoices(BackendSettings backend)
    {
        var choices = new List<BackendChoice> { new("My own backend", null) };
        choices.AddRange(backend.SavedRemotes.Select(remote => new BackendChoice(remote.DisplayName, remote)));
        if (backend.UseRemote && !backend.SavedRemotes.Any(remote => BackendChoice.Same(remote, backend.Remote)))
        {
            choices.Add(new BackendChoice(backend.Remote.DisplayName, backend.Remote));
        }

        if (!BackendChoices.SequenceEqual(choices))
        {
            BackendChoices.Clear();
            foreach (var choice in choices)
            {
                BackendChoices.Add(choice);
            }
        }

        SelectedBackendChoice = backend.UseRemote
            ? BackendChoices.Skip(1).FirstOrDefault(choice => BackendChoice.Same(choice.Remote!, backend.Remote))
            : BackendChoices[0];
    }

    partial void OnSelectedBackendChoiceChanged(BackendChoice? value)
    {
        if (_syncing || value is null)
        {
            return;
        }

        var current = _host.Settings.Backend;
        if (value.Remote is null ? !current.UseRemote : current.UseRemote && BackendChoice.Same(value.Remote, current.Remote))
        {
            return;
        }

        var updated = SettingsStore.Clone(_host.Settings);
        updated.Backend.UseRemote = value.Remote is not null;
        if (value.Remote is not null)
        {
            updated.Backend.Remote = value.Remote.Copy();
        }

        if (!Save(updated))
        {
            return;
        }

        Toast(value.Remote is null ? "Playing on your own backend" : $"Playing on {value.Label}", "AccentBrush");
    }

    private const string CouldNotSave = "Your settings couldn't be saved, so nothing was changed";

    /// <summary>
    /// Saves a choice made on Home or Servers. WPF swallows what a setter bound to a switch throws, so on a full drive the
    /// switch did nothing and said nothing.
    /// </summary>
    private bool Save(LauncherSettings updated)
    {
        try
        {
            _host.SaveSettings(updated);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _host.Log.Write($"Couldn't save the settings: {exception.Message}");
            Toast($"{CouldNotSave}: {Explain.Why(exception)}", "BadBrush");
            QueueRefresh();
            return false;
        }
    }

    [RelayCommand]
    private void UseOwnBackend()
    {
        var updated = SettingsStore.Clone(_host.Settings);
        updated.Backend.UseRemote = false;
        Save(updated);
    }

    partial void OnHostingChanged(bool value)
    {
        if (!_syncing && value != _host.Servers.Enabled)
        {
            var updated = SettingsStore.Clone(_host.Settings);
            updated.Servers.Enabled = value;
            Save(updated);
        }
    }

    partial void OnHostTheCombineChanged(bool value)
    {
        if (_syncing || value == _host.Settings.Servers.HostTheCombine)
        {
            return;
        }

        var updated = SettingsStore.Clone(_host.Settings);
        updated.Servers.HostTheCombine = value;
        Save(updated);
    }

    partial void OnHostCreativeChanged(bool value)
    {
        if (_syncing || value == _host.Settings.Servers.HostCreative)
        {
            return;
        }

        var updated = SettingsStore.Clone(_host.Settings);
        updated.Servers.HostCreative = value;
        Save(updated);
    }

    partial void OnHostPartyRoyaleChanged(bool value)
    {
        if (_syncing || value == _host.Settings.Servers.HostPartyRoyale)
        {
            return;
        }

        var updated = SettingsStore.Clone(_host.Settings);
        updated.Servers.HostPartyRoyale = value;
        Save(updated);
    }

    partial void OnHostZeroCrisisFinaleChanged(bool value)
    {
        if (_syncing || value == _host.Settings.Servers.HostZeroCrisisFinale)
        {
            return;
        }

        var updated = SettingsStore.Clone(_host.Settings);
        updated.Servers.HostZeroCrisisFinale = value;
        Save(updated);
    }

    partial void OnHostBattleRoyaleIslandChanged(bool value)
    {
        if (_syncing || value == _host.Settings.Servers.HostBattleRoyaleIsland)
        {
            return;
        }

        var updated = SettingsStore.Clone(_host.Settings);
        updated.Servers.HostBattleRoyaleIsland = value;
        Save(updated);
        if (value && Parts?.Admin is { } admin && AskUnreleasedIslands is { } ask)
        {
            _ = TurnOnUnreleasedIslandsAsync(admin, ask);
        }
    }

    private async Task TurnOnUnreleasedIslandsAsync(IAdminActions admin, Func<bool> ask)
    {
        if (await UnreleasedIslandsAsync(admin, ask, CancellationToken.None) is { } result)
        {
            Toast(result.Now, result.Done ? "GoodBrush" : "BadBrush");
        }
    }

    /// <summary>
    /// Turns on Unreleased Creative Islands, without which nobody has the Battle Royale island, after a yes. Null when there
    /// is nothing to do or it was a no: it is on, or the backend is a friend's or isn't running (the page says where it is).
    /// </summary>
    internal static async Task<AdminResult?> UnreleasedIslandsAsync(IAdminActions admin, Func<bool> ask, CancellationToken cancel)
    {
        const string setting = "unreleasedislands";
        return (await admin.OffersAsync([setting], "", cancel)).FirstOrDefault(offer => offer.Id == $"{setting}=on") is { } offer && ask()
            ? await admin.DoAsync(offer, cancel)
            : null;
    }

    partial void OnDecryptPackedBuildsChanged(bool value)
    {
        if (_syncing || value == _host.Settings.DecryptPackedBuilds)
        {
            return;
        }

        var updated = SettingsStore.Clone(_host.Settings);
        updated.DecryptPackedBuilds = value;
        Save(updated);
    }

    partial void OnPlayerNameChanged(string value) => _ = UpdateAuthRequirementsAsync();

    private async Task UpdateAuthRequirementsAsync()
    {
        var user = PlayerName.Trim();
        if (string.IsNullOrWhiteSpace(user))
        {
            PasswordRequired = false;
            PasswordHint = "Optional (defaults to Core)";
            return;
        }

        try
        {
            var reqs = await _host.GetAuthRequirementsAsync(user);
            if (reqs is null)
            {
                PasswordRequired = false;
                PasswordHint = "Optional (defaults to Core)";
                return;
            }

            PasswordRequired = reqs.PasswordRequired;
            PasswordHint = reqs.PasswordRequired ? "Required" : "Optional (defaults to Core)";
        }
        catch
        {
            // Ignore background requirement check failures
        }
    }

    [RelayCommand]
    private void SavePassword()
    {
        var password = Password.Trim();
        if (!string.IsNullOrWhiteSpace(password) &&
            !string.Equals(password, LaunchArguments.Password, StringComparison.OrdinalIgnoreCase) &&
            PasswordValidation.Validate(password) is { } error)
        {
            Message = error;
            return;
        }

        Message = "";
        if (password != _host.Settings.Password)
        {
            var updated = SettingsStore.Clone(_host.Settings);
            updated.Password = password;
            if (!Save(updated))
            {
                Message = CouldNotSave;
            }
        }
    }

    [RelayCommand]
    private void TurnOnHosting() => Hosting = true;

    [RelayCommand]
    private void ClearLogFilter() => LogFilter = "";

    /// <summary>
    /// Snapshot only (<c>--snapshot-hosting</c>): fills Servers with sample readings so the hosting-on layout can be
    /// drawn without starting a single server. The clock is stopped, so nothing refreshes the samples away.
    /// </summary>
    internal void ShowHostingPreview()
    {
        _clock.Stop();
        // _syncing keeps the setter from saving settings, and any settings-changed refresh from reading
        // Servers.Enabled (false, as the pool never started) back over the samples.
        _syncing = true;
        try
        {
            Hosting = true;
            // The same rules Refresh uses: one of the five samples is ready, two boot together, one waits for them and one failed.
            HostingLine = "1 / 5 servers ready";
            ShowsBattleRoyale = true;
            HasBattleRoyale = true;
            HasCreative = true;
            HasTheCombine = true;
            HasCreativeServer = true;
            HasPartyRoyaleServer = true;
            HasBattleRoyaleIsland = true;
            HostBattleRoyaleIsland = true;
            Instances = 2;
            BattleRoyaleInstances = 3;
            ServersSummary = "1 / 5 ready";
            ServersDetail = "Servers 1 and 3 are booting";
            ServersBrush = Brush("BusyBrush");
            PlayersSummary = "1 player";
            PlayersDetail = "In the matches this PC hosts";
            PlayersBrush = Brush("GoodBrush");
            BackendSummary = "Running";
            BackendBrush = Brush("GoodBrush");
            CanRestartServers = true;
            AssetsVisible = false;
            RemoteHosting = false;

            Servers.Clear();
            Servers.Add(PreviewRow(1, ServerState.Starting, 4020, 42, [], null, false, "booting, 42 s"));
            Servers.Add(PreviewRow(2, ServerState.Ready, 4100, 720, [7777], new SessionPlayers(1, 4), false));
            BattleRoyaleServers.Clear();
            BattleRoyaleServers.Add(PreviewRow(3, ServerState.Starting, 5100, 41, [], null, true, "booting, 41 s"));
            BattleRoyaleServers.Add(PreviewRow(4, ServerState.Waiting, null, 0, [], null, true,
                $"waiting for Servers 1 and 3 to be ready: {BootRoom.Refusal(new PcResources(16L << 30, 8, 0), 2)}"));
            // The longest kind of reason a card has to fit.
            BattleRoyaleServers.Add(PreviewRow(5, ServerState.Waiting, null, 0, [], null, true,
                $"next start in 40 s: it stopped before it was ready, 0xC0000005 (3 failed starts in a row). {BootRoom.LowMemory(new PcResources(1L << 30, 8, 0))}", failed: true));
            RefreshPorts();
        }
        finally
        {
            _syncing = false;
        }
    }

    private ServerRowViewModel PreviewRow(int instance, ServerState state, int? pid, int upSeconds, int[] ports, SessionPlayers? players, bool battleRoyale, string note = "", bool failed = false,
        string? mode = null, double gigabytes = 2.4, int crashes = 0, GameCrash? crash = null, bool recovering = false)
    {
        var row = new ServerRowViewModel(_host.Servers, ShowServerLog);
        row.Update(
            new ServerSlotView(instance, state, pid, upSeconds > 0 ? DateTimeOffset.UtcNow.AddSeconds(-upSeconds) : null, 0, ports, note, Failed: failed, Crashes: crashes, LastCrash: crash, Recovering: recovering),
            battleRoyale ? players?.ForBattleRoyale() : players,
            mode ?? (battleRoyale ? "Battle Royale" : "Save the World"), "Fortnite 15.50", true, (long)(gigabytes * (1L << 30)));
        return row;
    }

    /// <summary>For the pictures: three servers, all well, or one of them after a crash (<paramref name="recovering"/>: its next one still starts).</summary>
    internal void ShowServersPreview(bool crashed, bool recovering)
    {
        ShowHostingPreview();
        _syncing = true;
        var at = DateTime.Today.AddHours(14).AddMinutes(32);
        var crash = new GameCrash(new DateTimeOffset(at), 0xC0000005, TimeSpan.FromMinutes(21), false, CrashCause.Unknown, ["Server_log_5100.txt"]);
        (Instances, BattleRoyaleInstances) = (1, 2);
        (ServersSummary, ServersDetail) = recovering ? ("2 / 3 ready", "Server 2 is booting") : ("3 / 3 ready", "All servers are up");
        HostingLine = recovering ? "2 / 3 servers ready" : "3 / 3 servers ready";
        ServersBrush = Brush(recovering ? "BusyBrush" : "GoodBrush");
        PlayersSummary = "36 players";
        Servers.Clear();
        Servers.Add(PreviewRow(1, ServerState.Ready, 4020, 4330, [7777], new SessionPlayers(2, 4), false, gigabytes: 2.1));
        BattleRoyaleServers.Clear();
        BattleRoyaleServers.Add(recovering
            ? PreviewRow(2, ServerState.Starting, 5230, 38, [], null, true, "booting, 38 s", true, gigabytes: 1.2, crashes: 1, crash: crash, recovering: true)
            : PreviewRow(2, ServerState.Ready, 5100, 760, [7778], new SessionPlayers(34, 100), true, gigabytes: 3.4, crashes: crashed ? 2 : 0, crash: crashed ? crash : null));
        BattleRoyaleServers.Add(PreviewRow(3, ServerState.Ready, 5400, 1210, [7779], new SessionPlayers(0, 16), true, mode: "Creative", gigabytes: 2.8));
        RefreshPorts();
        _syncing = false;
    }

    /// <summary>The strip is one list so a fourth reading is a record here, not another 25 lines of markup.</summary>
    private void RefreshHomeTiles()
    {
        HomeTile[] tiles =
        [
            new("Servers", ServersSummary, ServersDetail, ServersDetail, ServersBrush, NavigateCommand, LauncherPage.Servers),
            new("Core-Backend", BackendSummary, BackendTileDetail, BackendDetail, BackendBrush, OpenSettingsTabCommand, "2"),
            new("Core DLLs", DllSummary, DllTileDetail, DllDetail, DllBrush, OpenSettingsTabCommand, "1"),
            new("Players", PlayersSummary, PlayersDetail, PlayersDetail, PlayersBrush, NavigateCommand, LauncherPage.Servers),
        ];

        if (!tiles.SequenceEqual(HomeTiles))
        {
            HomeTiles = tiles;
        }
    }

    /// <summary>Opens Settings' Builds tab, which is where a missing build is added.</summary>
    [RelayCommand]
    private void OpenBuilds() => OpenSettingsTab("0");

    [RelayCommand]
    private void RestartServers()
    {
        foreach (var slot in _host.Servers.Slots.Where(slot => slot.ProcessId is not null || slot.Held))
        {
            _host.Servers.Restart(slot.Instance);
        }
    }

    [RelayCommand]
    private void SavePlayerName()
    {
        var name = PlayerName.Trim();
        if (PasswordValidation.ValidateUsername(name) is { } error)
        {
            Message = error;
            return;
        }

        Message = "";
        if (name != _host.Settings.PlayerName)
        {
            var updated = SettingsStore.Clone(_host.Settings);
            updated.PlayerName = name;
            if (!Save(updated))
            {
                Message = CouldNotSave;
                return;
            }

            _ = UpdateAuthRequirementsAsync();
        }
    }

    /// <summary>
    /// "Server 3", or "Battle Royale server 3" when the servers host both modes, with the build after it when it isn't
    /// the selected one (another build's extra server, or one Switch idle servers moved: Core-Launcher #18), and the
    /// playlist a server hosts alone (The Combine). All from what the slot's own server hosts (Core-Launcher #27).
    /// </summary>
    private string ServerName(ServerSlotView slot)
    {
        var name = !_host.AnyBattleRoyale ? $"Server {slot.Instance}"
            : _host.HostsBattleRoyale(slot) ? $"Battle Royale server {slot.Instance}"
            : $"Save the World server {slot.Instance}";
        return OtherBuild(slot) is { } build ? $"{name} ({build})" : name;
    }

    /// <summary>
    /// The name of the build <paramref name="slot"/>'s server hosts when it isn't the selected build, and the playlist
    /// it hosts alone (The Combine, Creative, Party Royale, the Battle Royale island, the Zero Crisis Finale); otherwise null.
    /// </summary>
    private string? OtherBuild(ServerSlotView slot)
    {
        var hosting = _host.ServerHosting(slot);
        var build = hosting is not null && !string.Equals(hosting.Build, _host.Settings.FindSelectedBuild()?.Name, StringComparison.OrdinalIgnoreCase)
            ? hosting.Build
            : null;
        var playlist = hosting?.Playlist?.Name;
        return build is null ? playlist : playlist is null ? build : $"{build}, {playlist}";
    }

    private void SyncServerRows(ObservableCollection<ServerRowViewModel> rows, IReadOnlyList<ServerSlotView> slots, bool battleRoyale)
    {
        while (rows.Count > slots.Count)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        for (var index = 0; index < slots.Count; ++index)
        {
            if (index == rows.Count)
            {
                rows.Add(new ServerRowViewModel(_host.Servers, ShowServerLog, words => Report(words, ReportAbout.Game, !battleRoyale ? "Save the World" : _host.BuildHasCreative ? null : "Battle Royale"),
                    logs => _ = SendCrashLogsAsync(logs)));
            }

            var slot = slots[index];
            var hosted = _host.ServerHosting(slot);
            // Only while the page is open: nobody else reads it.
            long? memory = CurrentPage == LauncherPage.Servers && slot.ProcessId is { } process ? ProcessMemory.WorkingSet(process) : null;
            rows[index].Update(slot, battleRoyale ? _host.ServerPlayers(slot)?.ForBattleRoyale() : _host.ServerPlayers(slot),
                hosted?.Playlist?.Name ?? (battleRoyale ? "Battle Royale" : "Save the World"),
                hosted?.Build ?? _host.Settings.FindSelectedBuild()?.Name ?? "", _host.Servers.Enabled, memory,
                slot.ProcessId is not null && _host.ServerAssignment(slot.Instance)?.Build is { } next && hosted is not null && next != hosted.Build ? next : null);
        }
    }

    /// <summary>Every UDP port the server cards show, each once, in card order.</summary>
    private int[] HostingPorts() => [.. Servers.Concat(BattleRoyaleServers).SelectMany(row => row.Ports).Distinct()];

    private void RefreshPorts() =>
        PortsHint = PortsHintText(HostingPorts(), BackendForwardPort(_host.Settings.Backend.UseRemote, _host.Backend.Port, _host.Settings.Backend.Port));

    /// <summary>
    /// The TCP port to forward for this PC's own backend: the port it actually bound (Settings allows 0, which lets the
    /// backend pick one), else the configured one, else none while it isn't known yet. A friend's backend is theirs to
    /// forward.
    /// </summary>
    internal static int? BackendForwardPort(bool useRemote, int? livePort, int configuredPort) =>
        useRemote ? null
        : livePort is > 0 ? livePort
        : configuredPort > 0 ? configuredPort
        : null;

    /// <summary>
    /// The port-forwarding line under the steppers. A friend's backend is reached by that friend, so only the game's
    /// UDP ports are the host's job then; your own backend also needs its TCP port or friends can't join at all.
    /// </summary>
    internal static string PortsHintText(IReadOnlyList<int> ports, int? ownBackendPort) => ports.Count == 0 ? ""
        : ownBackendPort is { } port ? $"Playing with friends outside your network? Forward UDP {PortsText(ports)} and TCP {port} (the backend) on your router."
        : $"Playing with friends outside your network? Forward UDP {PortsText(ports)} on your router.";

    /// <summary>The ports as a router's port fields take them: "7777, 15000".</summary>
    internal static string PortsText(IEnumerable<int> ports) => string.Join(", ", ports.Distinct());

    [RelayCommand]
    private void CopyPorts()
    {
        var ports = HostingPorts();
        if (ports.Length == 0)
        {
            return;
        }

        var text = PortsText(ports);
        Clipboard.SetText(text);
        Toast($"Copied UDP {text}", "GoodBrush");
    }

    /// <summary>
    /// Copies what a bug report needs (reports often arrive without it): the version, OS, build, backend and server
    /// state, and where the logs are. No password or account details.
    /// </summary>
    [RelayCommand]
    private void CopyDiagnostics()
    {
        var build = _host.Settings.FindSelectedBuild();
        var report = Diagnostics(
            Version,
            $"{RuntimeInformation.OSDescription} · .NET {Environment.Version}",
            _host.Paths.Root,
            build is null ? "none" : $"{build.Name} (CL-{build.Changelist})",
            DllSummary,
            string.Join(" · ", new[] { BackendSummary, BackendDetail }.Where(part => part.Length > 0)),
            string.Join(" · ", new[] { ServersSummary, ServersDetail }.Where(part => part.Length > 0)),
            _host.Paths.Logs);
        Clipboard.SetText(report);
        Toast("Diagnostics copied: paste them into your issue", "GoodBrush");
    }

    /// <summary>The bug-report block, one reading per line.</summary>
    internal static string Diagnostics(string version, string runtime, string dataFolder, string build, string core, string backend, string servers, string logsFolder) =>
        string.Join(Environment.NewLine, new[]
        {
            $"Core Launcher {version}",
            $"OS: {runtime}",
            $"Data folder: {dataFolder}",
            $"Build: {build}",
            $"Core: {core}",
            $"Backend: {backend}",
            $"Servers: {servers}",
            $"Logs: {logsFolder}",
        });

    [RelayCommand]
    private void ChangeBattleRoyaleInstances(string delta)
    {
        var updated = SettingsStore.Clone(_host.Settings);
        updated.Servers.BattleRoyaleInstances = Math.Clamp(updated.Servers.BattleRoyaleInstances + int.Parse(delta), 0, SettingsStore.MaxInstances);
        if (updated.Servers.BattleRoyaleInstances != _host.Settings.Servers.BattleRoyaleInstances)
        {
            Save(updated);
        }
    }

    [RelayCommand]
    private void ChangeInstances(string delta)
    {
        var updated = SettingsStore.Clone(_host.Settings);
        updated.Servers.Instances = Math.Clamp(updated.Servers.Instances + int.Parse(delta), 0, SettingsStore.MaxInstances);
        if (updated.Servers.Instances != _host.Settings.Servers.Instances)
        {
            Save(updated);
        }
    }

    [RelayCommand]
    private async Task PlayAsync()
    {
        if (ClientRunning)
        {
            _host.StopClient(_host.Settings.PlayerName);
            return;
        }

        // SavePassword clears the message: a name that isn't allowed then played on as the one saved before.
        SavePlayerName();
        if (Message.Length == 0)
        {
            SavePassword();
        }

        if (Message.Length > 0)
        {
            return;
        }

        Busy = true;
        try
        {
            await _host.PlayAsync();
            ShowLaunchSplash(_host.Settings.PlayerName);
        }
        catch (Exception exception)
        {
            Fail(exception.Message);
            _host.Log.Write($"Play: {exception.Message}");
        }
        finally
        {
            Busy = false;
            Refresh();
        }
    }

    [RelayCommand]
    private void RetryServerAssets() => _host.ServerAssets.Retry();

    [RelayCommand]
    private async Task LaunchAnotherClientAsync()
    {
        var suggestion = Enumerable.Range(2, 99).Select(number => $"{_host.Settings.PlayerName}{number}").First(name => _host.ClientFor(name) is null);
        if (PromptLogin?.Invoke(suggestion, ValidateLogin) is not { } credentials)
        {
            return;
        }

        var (login, password) = credentials;

        Message = "";
        try
        {
            await _host.PlayAsync(login, password);
            ShowLaunchSplash(login);
            Toast($"Starting a client as {login}", "GoodBrush");
        }
        catch (Exception exception)
        {
            Fail(exception.Message);
            _host.Log.Write($"Play as {login}: {exception.Message}");
        }
        finally
        {
            Refresh();
        }
    }

    /// <summary>Shows the build's EasyAntiCheat splash (<see cref="EacSplash"/>) while <paramref name="login"/>'s client starts, when the setting is on and the build has one.</summary>
    private void ShowLaunchSplash(string login)
    {
        if (_host.Settings.FindSelectedBuild() is not { } build || EacSplash.Find(_host.Settings, build) is not { } image || _host.ClientFor(login) is not { } session)
        {
            return;
        }

        try
        {
            new EacSplashWindow(image, session.Game).Show();
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or InvalidOperationException)
        {
            _host.Log.Write($"EasyAntiCheat splash: {exception.Message}");
        }
    }

    private string? ValidateLogin(string login) =>
        PasswordValidation.ValidateUsername(login) is { } error ? error
        : _host.ClientFor(login.Trim()) is not null ? $"{login.Trim()} is already in the game"
        : null;

    [RelayCommand]
    private void RunStatusAction() => _statusAction?.Invoke();

    [RelayCommand]
    private void Navigate(LauncherPage page) => CurrentPage = page;

    [RelayCommand]
    private void OpenSettingsTab(string tab)
    {
        CurrentPage = LauncherPage.Settings;
        if (Settings is not null)
        {
            Settings.SelectedTab = int.Parse(tab);
        }
    }

    [RelayCommand]
    private async Task RestartBackendAsync()
    {
        await _host.RestartBackendAsync();
        Refresh();
    }

    [RelayCommand]
    private async Task StopBackendAsync()
    {
        await _host.StopBackendAsync();
        Refresh();
    }

    [RelayCommand]
    private void CheckForUpdates() => _host.CheckForUpdates();

    [RelayCommand]
    private void OpenAdminPanel()
    {
        if (_host.Backend.AdminPanelUrl is { } url)
        {
            Open(url);
        }
    }

    [RelayCommand]
    private async Task RegisterAsync()
    {
        if (!_host.Backend.Running && !_host.Settings.Backend.UseRemote)
        {
            _host.StartBackend();
            await _host.Backend.WaitReadyAsync(TimeSpan.FromSeconds(5));
        }

        if (_host.RegisterUrl is { } url)
        {
            Open(url);
        }
    }

    /// <summary>Copies the complete log (<see cref="LogChannel.ReadAll"/>), not only the lines the tab still holds.</summary>
    [RelayCommand]
    private async Task CopyLogAsync()
    {
        if (SelectedLog is { } log)
        {
            var filter = LogFilter;
            var lines = await Task.Run<IReadOnlyList<string>>(() =>
            {
                var all = log.Channel.ReadAll();
                return filter is { Length: > 0 } ? [.. all.Where(line => LogView.Matches(line, filter))] : all;
            });

            Clipboard.SetText(string.Join(Environment.NewLine, lines));
            Toast($"{log.Name} log copied: {lines.Count:N0}{(filter is { Length: > 0 } ? " matching" : "")} {(lines.Count == 1 ? "line" : "lines")}", "GoodBrush");
        }
    }

    [RelayCommand]
    private void OpenLogsFolder()
    {
        Directory.CreateDirectory(_host.Paths.Logs);
        Open(_host.Paths.Logs);
    }

    [RelayCommand]
    private static void OpenLink(string url) => Open(url);

    /// <summary>
    /// The launcher updates itself (<see cref="OwnUpdate"/>); this is for the player who doesn't want to wait for the next
    /// start after a failure. A copy that can't replace itself opens GitHub.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUpdateLauncher))]
    private async Task UpdateLauncherAsync()
    {
        if (_host.Updater.Available is not { } release)
        {
            return;
        }

        if (_host.Updater.Executable is not { } executable || !_host.Update.ByItself)
        {
            Open(CoreLinks.Releases);
            return;
        }

        // The update closes the launcher without asking again.
        if (!LeaveSettings())
        {
            return;
        }

        var evenInUse = _host.Update.InUse();
        if (evenInUse && !MessageDialog.Ask(Application.Current.MainWindow, "Update now?", $"The update waits because {_host.Update.Reason?.Invoke() ?? "a match runs"}. The launcher restarts for it, and that ends every match and server it started on this PC.", "Update now", "Wait"))
        {
            return;
        }

        if (await _host.Update.NowAsync(CancellationToken.None, evenInUse))
        {
            return;
        }

        Refresh();
        if (_host.Update is { Stage: OwnUpdateStage.Failed, Problem: { } why })
        {
            MessageDialog.Tell(Application.Current.MainWindow, "The update failed", $"{release.Tag}: {why}.\n\nThis version goes on working, and the next start tries again. You can also download CoreLauncher.exe from GitHub yourself and put it in {Path.GetDirectoryName(executable)}.", bad: true,
                report: () => Report($"The update to {release.Tag} failed: {why}", ReportAbout.Launcher));
        }
    }

    private bool CanUpdateLauncher() => !_host.Update.ByItself || _host.Update.Stage is OwnUpdateStage.None or OwnUpdateStage.Waiting or OwnUpdateStage.Failed;

    private async void ChooseBuildFolder()
    {
        if (PickFolder?.Invoke("Pick your Fortnite build folder (the one with Engine and FortniteGame)") is not { } folder)
        {
            return;
        }

        var allowUnsupported = _host.Settings.AllowUnsupportedBuilds;
        var (detected, (description, brush)) = await Task.Run(() =>
        {
            var found = BuildDetector.Detect(folder);
            return (found, BuildMessages.Describe(found, allowUnsupported));
        });
        if (detected is null)
        {
            Toast(description, brush);
            return;
        }

        var updated = SettingsStore.Clone(_host.Settings);
        var build = KnownBuilds.Use(updated, detected);
        if (!Save(updated))
        {
            return;
        }

        Toast(KnownBuilds.SupportOf(build.Changelist) switch
        {
            BuildSupport.Full => $"Using {build.Name}",
            BuildSupport.InProgress => $"Using {build.Name}: {KnownBuilds.InProgressNote}",
            _ => description,
        }, brush);
    }

    private void UseRunningBackend()
    {
        var updated = SettingsStore.Clone(_host.Settings);
        updated.Backend.UseRemote = false;
        updated.Backend.Source = BackendSource.External;
        Save(updated);
    }

    private void UseManagedBackend()
    {
        var updated = SettingsStore.Clone(_host.Settings);
        updated.Backend.UseRemote = false;
        updated.Backend.Source = BackendSource.Managed;
        Save(updated);
    }

    internal static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });

    private static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    internal static string Elapsed(DateTime startedAt) => Elapsed(DateTime.UtcNow - startedAt);

    // "up 2h", "up 12m", "up 5m 10s": no zero units on the card's details line.
    internal static string Elapsed(TimeSpan elapsed) =>
        elapsed.TotalHours >= 1 ? elapsed.Minutes > 0 ? $"{(int)elapsed.TotalHours}h {elapsed.Minutes}m" : $"{(int)elapsed.TotalHours}h"
        : elapsed.TotalMinutes >= 1 ? elapsed.Seconds > 0 ? $"{elapsed.Minutes}m {elapsed.Seconds}s" : $"{elapsed.Minutes}m"
        : $"{elapsed.Seconds}s";

    internal static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}

/// <summary>One reading in Home's status strip: what it says, how it reads, and where clicking it goes.</summary>
public sealed record HomeTile(string Label, string Value, string Detail, string Tooltip, Brush Tone, ICommand Command, object? Parameter);

public sealed partial class ClientRowViewModel(LauncherHost host, Action<string> showLog) : ObservableObject
{
    [ObservableProperty]
    public partial string Login { get; set; } = "";

    [ObservableProperty]
    public partial string Details { get; set; } = "";

    [ObservableProperty]
    public partial Brush StateBrush { get; set; } = Brushes.Gray;

    public void Update(ClientSession session)
    {
        Login = session.Login;
        (Details, StateBrush) = session.Game.HasWindow ? ($"up {MainViewModel.Elapsed(session.Game.StartedAt)}", MainViewModel.Brush("GoodBrush"))
            : (GameWindows.LoadingText, MainViewModel.Brush("BusyBrush"));
    }

    [RelayCommand]
    private void Close() => host.StopClient(Login);

    [RelayCommand]
    private void ViewLog() => showLog(Login);
}

public sealed class LogTabViewModel(LogChannel channel, int? server = null)
{
    /// <summary>The server slot whose log this is, which takes commands; null for the other tabs.</summary>
    public int? Server { get; } = server;

    public LogChannel Channel { get; } = channel;

    public string Name => Channel.Name;
}

public sealed record ToastViewModel(string Text, Brush Brush);

/// <summary>A line of the launcher's log as Home shows it: "14:32" and the words, all of it (<see cref="Whole"/>) when pointed at.</summary>
public sealed record ActivityLine(string Time, string Text, string Whole)
{
    /// <summary>"[14:32:07.123] Settings saved"; a line without a time keeps its words.</summary>
    public static ActivityLine Of(string line) =>
        line.Length > 15 && line[0] == '[' && line[3] == ':' && line[6] == ':' && line.IndexOf(']') is > 0 and var end ? new(line[1..6], line[(end + 1)..].TrimStart(), line) : new("", line, line);
}

/// <summary>One entry of Home's "Play on" list: this PC's backend (no <see cref="Remote"/>) or a friend's.</summary>
public sealed record BackendChoice(string Label, RemoteBackend? Remote)
{
    public static bool Same(RemoteBackend left, RemoteBackend right) =>
        string.Equals(left.Name, right.Name, StringComparison.OrdinalIgnoreCase) && string.Equals(left.Address, right.Address, StringComparison.OrdinalIgnoreCase);

    public bool Equals(BackendChoice? other) =>
        other is not null && Label == other.Label && (Remote is null ? other.Remote is null : other.Remote is not null && Same(Remote, other.Remote));

    public override int GetHashCode() => HashCode.Combine(Label, Remote?.Address);
}
