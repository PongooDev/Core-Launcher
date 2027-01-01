using System.Text.Json;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Discord;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Native;
using Core.Launcher.Hosting.Paks;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting;

/// <summary>A running game client and the account it logged in with.</summary>
public sealed record ClientSession(string Login, RunningGame Game);

/// <summary>One line of setup or update progress: which component, and what is happening to it.</summary>
public sealed record ComponentProgress(string Component, string Status, bool Failed = false);

/// <summary>Everything the windows drive: settings, components and their updates, the backend, the client and the server pool.</summary>
public sealed class LauncherHost : IAsyncDisposable
{
    public const string RuntimeComponent = "Node.js";
    public const string BackendComponent = "Core-Backend";
    public const string DllComponent = "Core DLLs";

    private static readonly TimeSpan BackendReadyTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long GitHub gets at the start when everything is installed: Play, the backend and the servers wait for its answer.
    /// It is asked again in the background, with the usual patience.
    /// </summary>
    internal TimeSpan StartPatience { get; init; } = TimeSpan.FromSeconds(8);

    private readonly SettingsStore _store;
    private readonly JobObject _job = new();
    private readonly HttpClient _http;
    private readonly GitHubClient _github;
    private readonly BackendSessions _sessions = new(BackendSessions.CreateHttpClient(), TimeProvider.System);
    private readonly HttpClient _remoteCheck = RemoteBackendCheck.CreateHttpClient();
    private readonly BackendRegion _region = new(RemoteBackendCheck.CreateHttpClient(), TimeProvider.System);
    private readonly BackendDemand _demand = new(BackendSessions.CreateHttpClient(), TimeProvider.System);
    private readonly ServerSwitcher _switcher = new(TimeProvider.System);
    private IReadOnlyList<ServerAssignment> _plan = [];
    private bool _switching;
    private readonly BuildDecryptor _decryptor;
    private readonly GameLauncher _launcher;
    private readonly ServerStarter _starter;
    private readonly Dictionary<int, LogChannel> _serverLogs = [];
    private readonly Dictionary<string, LogChannel> _clientLogs = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ClientSession> _clients = [];
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _updating = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private Task _updates = Task.CompletedTask;
    private bool _started;
    private bool _cleaned;
    private string? _installProblem;

    /// <summary>For the own backend's remote admin panel (<see cref="BackendRemoteAdmin"/>).</summary>
    public HttpClient RemoteAdminHttp { get; } = BackendRemoteAdmin.CreateHttpClient();

    private readonly ServerLogRelay _serverLogRelay;

    /// <param name="http">For the downloads; the tests give their own.</param>
    /// <param name="updater">The launcher's own updater, for tests; by default the published exe's.</param>
    public LauncherHost(LauncherPaths paths, HttpClient? http = null, Func<GitHubClient, LauncherUpdater>? updater = null)
    {
        _http = http ?? GitHubClient.CreateHttpClient();
        Paths = paths;
        _store = new SettingsStore(paths.Settings);
        Log = new LogChannel("Launcher", Path.Combine(paths.Logs, "Launcher.log"), timestamp: true);
        BackendLog = new LogChannel("Backend", Path.Combine(paths.Logs, "Backend.log"));

        try
        {
            Settings = _store.Load();
            if (_store.Recovered is { } recovered)
            {
                Log.Write(recovered);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write($"Couldn't read {paths.Settings} ({exception.Message}); starting from the defaults");
            Settings = new LauncherSettings();
        }

        var github = _github = new GitHubClient(_http);
        Dlls = new DllStore(paths, github, Log.Write);
        Node = new NodeRuntime(paths, _http, Log.Write);
        BackendPackage = new BackendPackage(paths, github, Node, Log.Write, () => Backend is { Running: true, Target: { Start: true } target } ? target.Folder : null,
            () => Settings.Backend.DataFolder);
        Updater = updater?.Invoke(github) ?? new LauncherUpdater(github, LauncherUpdater.RunningVersion, LauncherUpdater.PublishedExecutable(typeof(LauncherHost).Assembly), Log.Write);
        Update = new OwnUpdate(Updater, TimeProvider.System, Log.Write) { InUse = () => InUse is not null, Reason = () => InUse };
        Update.Changed += OnChanged;
        Backend = new BackendHost(_job, BackendLog, Log);
        _serverLogRelay = new ServerLogRelay(RemoteAdminHttp, () => Backend.LocalEndpoint);
        _decryptor = new BuildDecryptor(Log.Write);
        _launcher = new GameLauncher(_job, Dlls, paths, Log, _decryptor);
        UserPaks = new UserPaks(paths.UserPaks, Log.Write);
        ServerAssets = new ServerAssets(_http, paths.ServerAssets, Log.Write);
        _starter = new ServerStarter(this);
        Servers = new ServerPool(_starter, Log, TimeProvider.System);
        _background = new BackgroundUpdates(TimeProvider.System) { InUse = () => InUse is not null, Check = CheckLaterAsync, Outdated = () => RunsOutdated, PutIn = RestartOutdatedAsync };
        RichPresence = new RichPresence(this, new DiscordPresence(DiscordPresence.ApplicationId, Log.Write), BackendPresence.CreateHttpClient());

        Backend.Changed += OnBackendChanged;
        _region.Changed += Servers.Wake;
        _sessions.Read += () =>
        {
            if (Servers.Slots.Any(slot => slot.State is ServerState.Waiting or ServerState.Registering))
            {
                Servers.Wake();
            }
        };
        Servers.Changed += OnChanged;
        Servers.Ticked += SwitchIdleServer;
        Servers.Ticked += () =>
        {
            // A check installs the backend and the DLLs: the restart waits for it.
            if (!CheckingForUpdates && !_shutdown.IsCancellationRequested)
            {
                _background.Tick();
                if (!_background.Working)
                {
                    Update.Tick(_shutdown.Token);
                }
            }
        };
        ServerAssets.Checked += Servers.Tick;
        ServerAssets.ProgressChanged += OnChanged;
        _decryptor.Changed += OnChanged;
    }

    private readonly BackgroundUpdates _background;

    // The DLLs' release each server was started with.
    private readonly Dictionary<int, string?> _serverReleases = [];

    public LauncherPaths Paths { get; }

    public LauncherSettings Settings { get; private set; }

    public LogChannel Log { get; }

    public LogChannel BackendLog { get; }

    public DllStore Dlls { get; }

    public NodeRuntime Node { get; }

    public BackendPackage BackendPackage { get; }

    public LauncherUpdater Updater { get; }

    /// <summary>Puts <see cref="Updater"/>'s newer release in without asking.</summary>
    public OwnUpdate Update { get; }

    public BackendHost Backend { get; }

    /// <summary>The opt-in trust of the local backend's https root, for buying V-Bucks on 7.00+ (Core-Backend #377).</summary>
    public LocalCertificateTrust CertificateTrust { get; } = new(new CurrentUserRootStore(), LocalCertificateTrust.CreateHttpClient());

    /// <summary>
    /// Whether Windows trusts this PC's backend's https root, from the last <see cref="CheckLocalHttpsAsync"/>, while the
    /// selected build opens its purchase page over https (7.00 and later); null otherwise (an older build, a friend's
    /// backend, the backend not ready) and before the first check.
    /// </summary>
    public LocalTrustStatus? LocalHttps { get; private set; }

    /// <summary>
    /// The Windows Firewall rules hosting for other PCs needs and whether Windows has them, from the last
    /// <see cref="CheckFirewallAsync"/> (Core-Backend #538); null before the first check.
    /// </summary>
    public HostingFirewallStatus? Firewall { get; private set; }

    public ServerPool Servers { get; }

    /// <summary>The player's Discord activity (CoreV2 #467); the app starts it with its window.</summary>
    public RichPresence RichPresence { get; }

    /// <summary>The player's own paks per game version, in a build only while its client runs.</summary>
    public UserPaks UserPaks { get; }

    /// <summary>The hosted build's server assets pak (Core-ServerAssets), checked before its first server starts.</summary>
    public ServerAssets ServerAssets { get; }

    /// <summary>What build decryption is doing right now (un-packing an Arxan build before launch); Idle when none is.</summary>
    public DecryptionProgress Decryption => _decryptor.Progress;

    public IReadOnlyList<ClientSession> Clients
    {
        get
        {
            lock (_gate)
            {
                return [.. _clients];
            }
        }
    }

    public ClientSession? ClientFor(string login) => Clients.FirstOrDefault(client => string.Equals(client.Login, login, StringComparison.OrdinalIgnoreCase));

    public bool CheckingForUpdates => !_updates.IsCompleted;

    /// <summary>A newer managed Core-Backend installed while the old one runs; it is used from the backend's next start.</summary>
    public string? BackendUpdateReady { get; private set; }

    public bool GamesRunning => Clients.Count > 0 || Servers.Slots.Any(slot => slot.ProcessId is not null);

    /// <summary>
    /// What an update of the launcher itself would end: a game or a press on Play, a server that has players (or whose
    /// backend doesn't say), a match of somebody else's server on this PC's backend, and a download of server assets. A
    /// server that only starts has nobody on it, and the next launcher starts it again. Null when there is nothing.
    /// </summary>
    private string? InUse
    {
        get
        {
            if (Clients.Count > 0 || PlayStep is not null)
            {
                return "your game is open";
            }

            if (ServerAssets.Progress.Active)
            {
                return "server files load";
            }

            return Servers.Slots.Any(slot => slot.State == ServerState.Ready && ServerPlayers(slot) is not { Current: 0 })
                || Backend is { ProcessId: not null, LocalEndpoint: { } own } && _sessions.AnyPlayers(own)
                ? "a server has players"
                : null;
        }
    }

    public bool AnythingRunning => GamesRunning || Backend.ProcessId is not null;

    /// <summary>Playing on a friend's backend: no backend runs here, and servers here host for theirs.</summary>
    public bool UsingRemote => Settings.Backend.UseRemote;

    /// <summary>Server <paramref name="instance"/>'s login: CoreServer-&lt;PC&gt;-{n} on a friend's backend (<see cref="ServerSettings.RemoteLoginFor"/>).</summary>
    public string ServerLogin(int instance) => ServerLogin(Settings, instance);

    private static string ServerLogin(LauncherSettings settings, int instance) =>
        settings.Backend.UseRemote ? settings.Servers.RemoteLoginFor(instance, Environment.MachineName) : settings.Servers.LoginFor(instance);

    /// <summary>
    /// The players in a ready server's matchmaking session (Core-Launcher #10), from the backend's session listing; null
    /// for a server that isn't ready, or when the backend doesn't list it or doesn't count players (an older backend).
    /// </summary>
    public SessionPlayers? ServerPlayers(ServerSlotView slot) => slot.State == ServerState.Ready ? _starter.Players(slot.Instance, slot.Ports) : null;

    /// <summary>The sessions the backend lists right now, read once (<see cref="Discord.RichPresence"/>).</summary>
    internal Task<IReadOnlyList<ListedSession>?> ListSessionsAsync(BackendEndpoint backend, CancellationToken cancellation) => _sessions.ListAsync(backend, cancellation);

    /// <summary>
    /// Why a friend's backend won't take this PC's servers, when it has said so: its Trusted Hosting IPs don't have this
    /// PC's IP (it answers 403). Null otherwise, and always on this PC's own backend.
    /// </summary>
    public string? HostingRefusal => Settings.Backend.UseRemote && Backend.Endpoint is { } friend && _sessions.Access(friend) == HostingAccess.Refused
        ? RefusalMessage(BackendDescription)
        : null;

    public static string RefusalMessage(string backend) =>
        $"{backend} refused this PC's servers (403): ask your friend to add this PC's public IP under Settings → Trusted Hosting IPs in their admin panel";

    /// <summary>
    /// The launcher installs and runs Core-Backend itself (not a folder, an outside one or a friend's): only then does
    /// it download Node.js and Core-Backend.
    /// </summary>
    public static bool ManagesBackend(BackendSettings settings) => !settings.UseRemote && settings.Source == BackendSource.Managed;

    public event Action? Changed;

    /// <summary>A client's game went down by itself: what to tell the player, and the crash when it was one (its logs).</summary>
    public event Action<string, GameCrash?>? ClientFailed;

    private static readonly TimeSpan EarlyExit = TimeSpan.FromSeconds(60);

    /// <summary>
    /// What to say about a game that ended with <paramref name="code"/> after running for <paramref name="ran"/>, or null:
    /// it ran for a while, was closed (0) or was stopped by the launcher or Task Manager (1).
    /// </summary>
    internal static string? EarlyExitMessage(BuildSettings build, TimeSpan ran, uint code) => code is 0 or 1 || ran >= EarlyExit ? null
        : $"{build.Name} closed by itself {ran.TotalSeconds:0} s after it started (0x{code:X8}). "
            + (BootRoom.LowMemory(PcResources.Read(0)) ?? BuildCheck.Problem(build) ?? "Logs → Client may say why. An antivirus that blocks the game or the Core DLLs does this too");

    /// <summary>What to say about a game that crashed, whenever that was.</summary>
    public static string CrashMessage(BuildSettings build, GameCrash crash)
    {
        if (crash.Ran < EarlyExit && crash.Hint is null && EarlyExitMessage(build, crash.Ran, crash.Code) is { } early)
        {
            return early;
        }

        var what = crash.Hang ? $"{build.Name} stood still and closed after {Ran(crash.Ran)}." : $"{build.Name} crashed after {Ran(crash.Ran)} (0x{crash.Code:X8}).";
        return (crash.Hint ?? BootRoom.LowMemory(PcResources.Read(0)) ?? BuildCheck.Problem(build)) is { } hint ? $"{what} {hint.TrimEnd('.')}." : what;
    }

    private static string Ran(TimeSpan ran) => ran < TimeSpan.FromMinutes(1) ? $"{ran.TotalSeconds:0} s" : ran < TimeSpan.FromHours(1) ? $"{(int)ran.TotalMinutes} min" : $"{(int)ran.TotalHours} h {ran.Minutes} min";

    /// <summary><see cref="DamagedSaveTheWorld"/>: Log is also Home's recent activity.</summary>
    private void DeleteDamagedSaveTheWorld(BuildSettings build, LogChannel output)
    {
        foreach (var line in DamagedSaveTheWorld.Delete(build))
        {
            Log.Write(line);
            output.Write($"(launcher) {line}");
        }
    }

    public LogChannel ClientLog(string login)
    {
        lock (_gate)
        {
            if (!_clientLogs.TryGetValue(login, out var channel))
            {
                channel = new LogChannel($"Client {login}");
                _clientLogs[login] = channel;
            }

            return channel;
        }
    }

    public LogChannel ServerLog(int instance)
    {
        lock (_gate)
        {
            if (!_serverLogs.TryGetValue(instance, out var channel))
            {
                channel = new LogChannel($"Server {instance}");
                _serverLogs[instance] = channel;
                _serverLogRelay.Follow(instance, channel);
            }

            return channel;
        }
    }

    /// <summary>Starts hosting: checks every component for updates, then starts the backend and lets the servers start.</summary>
    public void Start()
    {
        Log.Write($"Core Launcher {Updater.Current.ToString(3)}, data in {Paths.Root}");
        _started = true;
        Apply(Settings, previous: null);
        Servers.StartTimer();
        _serverLogRelay.Start();
        CheckForUpdates(startBackend: true);
    }

    public void CheckForUpdates(bool startBackend = false)
    {
        lock (_gate)
        {
            if (_updates.IsCompleted)
            {
                _background.Checked();
                var first = !_cleaned;
                _cleaned = true;
                _updates = Task.Run(async () =>
                {
                    // The servers and Play wait for this task, so nothing uses what is cleaned up.
                    if (first)
                    {
                        CleanUp();
                    }

                    var started = false;
                    var updatesItself = startBackend && first && Update.ByItself;
                    var launcherUnanswered = false;
                    void BackendDone()
                    {
                        if (!_shutdown.IsCancellationRequested && (startBackend || BackendInstalledSinceItFailed))
                        {
                            started = true;
                            StartBackend();
                        }
                    }

                    try
                    {
                        // At the start only: a player who asks for a check gets an answer to it.
                        var patience = startBackend && EverythingInstalled ? StartPatience : (TimeSpan?)null;
                        if (updatesItself)
                        {
                            _github.Patience = StartPatience;
                            _github.Unanswered = false;
                            if (await Update.AtStartAsync(_shutdown.Token))
                            {
                                return;
                            }

                            launcherUnanswered = _github.Unanswered;
                            // Not the same wait twice when GitHub doesn't answer at all.
                            patience = launcherUnanswered && patience is not null ? TimeSpan.FromSeconds(1) : patience;
                        }

                        await UpdateComponentsAsync(null, checkLauncher: !updatesItself, _shutdown.Token, patience, BackendDone);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch (Exception exception)
                    {
                        Log.Write($"Checking for updates failed: {exception}");
                    }

                    if (_shutdown.IsCancellationRequested)
                    {
                        return;
                    }

                    if (!started)
                    {
                        BackendDone();
                    }

                    if ((_github.Unanswered || launcherUnanswered) && startBackend)
                    {
                        Log.Write("GitHub didn't answer yet: starting with what is installed, and looking for updates in the background");
                        _ = CheckLaterAsync();
                    }
                    else
                    {
                        _ = FetchLauncherUpdateAsync();
                    }
                });
                _updates.ContinueWith(_ =>
                {
                    OnChanged();
                    Servers.Wake();
                }, TaskScheduler.Default);
                OnChanged();
            }
        }
    }

    /// <summary>What the last run left behind. Reads and deletes files, so not on the window's thread.</summary>
    private void CleanUp()
    {
        try
        {
            LauncherUpdater.CleanUp(Updater.Executable);
            Dlls.CleanUp();
            UserPaks.TakeAwayLeftovers();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Write($"Couldn't clean up after the last run: {exception.Message}");
        }
    }

    private bool EverythingInstalled
    {
        get
        {
            var settings = Settings;
            return (settings.Dlls.Source == DllSource.Local || Dlls.HasDownloaded)
                && (!ManagesBackend(settings.Backend) || (Node.Executable is not null && BackendPackage.Installed is not null));
        }
    }

    private async Task CheckLaterAsync()
    {
        try
        {
            await UpdateComponentsAsync(null, checkLauncher: true, _shutdown.Token);
        }
        catch (Exception exception)
        {
            if (!_shutdown.IsCancellationRequested)
            {
                Log.Write($"Checking for updates failed: {exception}");
            }

            return;
        }

        if (BackendInstalledSinceItFailed)
        {
            StartBackend();
        }

        OnChanged();
        await FetchLauncherUpdateAsync();
    }

    private bool RunsOutdated => BackendOutdated || OutdatedServers().Count > 0;

    private bool BackendOutdated => BackendUpdateReady is not null && ManagesBackend(Settings.Backend) && Backend.ProcessId is not null;

    private IReadOnlyList<int> OutdatedServers()
    {
        if (Settings.Dlls.Source != DllSource.Release || Dlls.ReleaseTag is not { } newest)
        {
            return [];
        }

        // Read outside the lock: the pool takes it while holding its own.
        var slots = Servers.Slots;
        lock (_gate)
        {
            return [.. slots.Where(slot => slot.State == ServerState.Ready && _serverReleases.GetValueOrDefault(slot.Instance, newest) != newest).Select(slot => slot.Instance)];
        }
    }

    /// <summary>Nobody plays: the backend and the servers start again on what was installed since they started.</summary>
    private async Task RestartOutdatedAsync()
    {
        try
        {
            if (BackendOutdated)
            {
                Log.Write($"Nobody plays: restarting the backend to use Core-Backend {BackendUpdateReady}");
                BackendUpdateReady = null;
                await Backend.StopAsync();
                if (_shutdown.IsCancellationRequested)
                {
                    return;
                }

                StartBackend();
            }

            foreach (var instance in OutdatedServers())
            {
                Log.Write($"Nobody plays: restarting server {instance} to use Core's DLLs {Dlls.ReleaseTag}");
                Servers.Restart(instance);
            }

            OnChanged();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            Log.Write($"Couldn't restart for an update: {exception.Message}");
        }
    }

    /// <summary>
    /// Downloads the launcher's update ahead, so that Update only swaps the exe and restarts. Not while a game runs: the
    /// match needs the connection more. For a launcher that doesn't put it in by itself (<see cref="OwnUpdate.ByItself"/>).
    /// </summary>
    private async Task FetchLauncherUpdateAsync()
    {
        if (Update.ByItself || Updater is not { Available: { } release, Executable: not null } || GamesRunning)
        {
            return;
        }

        try
        {
            await Updater.PrepareAsync(release, null, _shutdown.Token);
        }
        catch (OperationCanceledException)
        {
            // The launcher is closing, or the player pressed Update and that goes on with the download.
        }
        catch (Exception exception)
        {
            Log.Write($"Couldn't download Core Launcher {release.Tag} ahead: {exception.Message}. Update tries again");
        }
    }

    /// <summary>
    /// The backend couldn't start because it wasn't installed (the first start was offline), and now it is: its message says
    /// Check for updates installs it, so that also starts it, and the servers waiting for it.
    /// </summary>
    internal bool BackendInstalledSinceItFailed =>
        Backend is { State: BackendState.Failed, Target.Problem: not null } && TargetFor(Settings.Backend).Problem is null;

    /// <summary>
    /// Installs or updates what the settings need: the Node.js runtime and Core-Backend when the launcher manages the
    /// backend, and the release DLLs, all side by side. Returns false when the managed backend couldn't be installed.
    /// </summary>
    /// <param name="patience">How long GitHub gets to say what is newest, when shorter than usual.</param>
    /// <param name="backendDone">Called once the backend's part is over, which may be before the DLLs' is.</param>
    public async Task<bool> UpdateComponentsAsync(IProgress<ComponentProgress>? progress, bool checkLauncher, CancellationToken cancellation, TimeSpan? patience = null, Action? backendDone = null)
    {
        // Closing the launcher ends it whoever asked for it: setup's install had no way to be stopped, and its npm ran on.
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _shutdown.Token);
        cancellation = stopping.Token;
        await _updating.WaitAsync(cancellation);
        try
        {
            var settings = Settings;
            _github.Patience = patience;
            _github.Unanswered = false;
            Dlls.Configure(settings.Dlls);
            var launcher = checkLauncher ? CheckLauncherAsync(cancellation) : Task.CompletedTask;
            var dlls = Dlls.RefreshAsync(Report(progress, DllComponent), cancellation);
            async Task<bool> UpdateBackend()
            {
                var ready = await UpdateBackendAsync(settings, progress, cancellation);
                backendDone?.Invoke();
                return ready;
            }

            // Waits for all of them even when one fails: none may still be writing once the next check starts.
            var backend = UpdateBackend();
            await Task.WhenAll(launcher, dlls, backend);
            return await backend;
        }
        finally
        {
            _updating.Release();
        }
    }

    private async Task CheckLauncherAsync(CancellationToken cancellation)
    {
        try
        {
            await Updater.CheckAsync(cancellation);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            Log.Write($"Couldn't check for a launcher update: {exception.Message}");
        }
    }

    private async Task<bool> UpdateBackendAsync(LauncherSettings settings, IProgress<ComponentProgress>? progress, CancellationToken cancellation)
    {
        if (!ManagesBackend(settings.Backend))
        {
            return true;
        }

        try
        {
            await Node.EnsureAsync(Report(progress, RuntimeComponent), cancellation);
            progress?.Report(new ComponentProgress(RuntimeComponent, $"Node.js {Node.Version}"));
            var updated = await BackendPackage.UpdateAsync(settings.Backend.Repository, Report(progress, BackendComponent), cancellation, Backend.NeedsRepair);
            _installProblem = null;
            progress?.Report(new ComponentProgress(BackendComponent, $"Core-Backend {BackendPackage.Installed?.Id}"));
            if (updated is not null && Backend.ProcessId is not null)
            {
                BackendUpdateReady = updated.Id;
                Log.Write($"Core-Backend {updated.Id} is installed; restart the backend to use it");
            }

            return true;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException or TaskCanceledException or JsonException or System.ComponentModel.Win32Exception)
        {
            _installProblem = Explain.Why(exception);
            Log.Write($"Couldn't install Core-Backend: {exception.Message}");
            var component = Node.Executable is null ? RuntimeComponent : BackendComponent;
            progress?.Report(new ComponentProgress(component, _installProblem, Failed: true));
            return BackendPackage.Installed is not null;
        }
    }

    private static Progress<string>? Report(IProgress<ComponentProgress>? progress, string component) =>
        progress is null ? null : new Progress<string>(status => progress.Report(new ComponentProgress(component, status)));

    /// <summary>What the backend settings point at right now.</summary>
    public BackendTarget TargetFor(BackendSettings settings)
    {
        if (settings.UseRemote)
        {
            return BackendEndpoint.TryParse(settings.Remote.Address, out var friend, out var problem)
                ? BackendTarget.Friend(friend, settings.Remote.Name)
                : BackendTarget.FriendProblem(settings.Remote.Address.Length == 0 ? "Enter your friend's backend address (Settings → Backend)" : problem, settings.Remote.Name);
        }

        return settings.Source switch
        {
            BackendSource.External => BackendTarget.Running(settings.Port),
            BackendSource.Folder => new(true, settings.Node, settings.Folder, settings.DataFolder.Length > 0 ? settings.DataFolder : Path.Combine(settings.Folder, "data"), settings.Port),
            _ => BackendPackage.Installed is { } installed && Node.Executable is { } node
                ? new(true, node, installed.Folder, settings.DataFolder.Length > 0 ? settings.DataFolder : Paths.BackendData, settings.Port) { Managed = true }
                : new(true, "", "", "", settings.Port, _installProblem is { } why
                    ? $"Core-Backend isn't installed yet: {why}. Check for updates tries again"
                    : "Core-Backend isn't installed yet; Check for updates installs it"),
        };
    }

    public string BackendDescription
    {
        get
        {
            var backend = Settings.Backend;
            if (backend.UseRemote)
            {
                return $"{(backend.Remote.Name.Length > 0 ? backend.Remote.Name + "'s backend" : "a friend's backend")} at {backend.Remote.Address}";
            }

            return backend.Source switch
            {
                BackendSource.External => $"Already running on port {backend.Port}",
                BackendSource.Folder => $"Folder: {backend.Folder}",
                _ => BackendPackage.Installed is { } installed
                    ? $"Core-Backend {installed.Id}, Node.js {Node.Version}{(BackendUpdateReady is { } ready ? $" ({ready} installed, restart the backend to use it)" : "")}"
                    : "Core-Backend not installed yet",
            };
        }
    }

    public void StartBackend()
    {
        Backend.Configure(TargetFor(Settings.Backend));
        Backend.Start();
    }

    /// <param name="settingsChanged">The running backend is no longer the one the settings name, so it stops first.</param>
    public async Task RestartBackendAsync(bool settingsChanged = false)
    {
        // Otherwise it runs on while the update is looked for, downloaded and unpacked (npm ci takes minutes): players in
        // a match need it.
        if (settingsChanged)
        {
            await Backend.StopAsync();
        }

        if (ManagesBackend(Settings.Backend))
        {
            try
            {
                await UpdateComponentsAsync(null, checkLauncher: false, _shutdown.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                Log.Write($"Checking for updates failed: {exception}");
            }
        }

        if (!settingsChanged)
        {
            await Backend.StopAsync();
        }

        BackendUpdateReady = null;
        StartBackend();
        OnChanged();
    }

    public Task StopBackendAsync() => Backend.StopAsync();

    /// <summary>
    /// Keeps the launcher window's size and whether it was maximized for the next launch. Saved on its own: the window
    /// closes with the app, and <see cref="SaveSettings"/> would apply every setting again (restarting the backend
    /// among them).
    /// </summary>
    public void SaveWindowSize(double width, double height, bool maximized = false)
    {
        if (width < 1 || height < 1 || (Settings.WindowWidth == width && Settings.WindowHeight == height && Settings.WindowMaximized == maximized))
        {
            return;
        }

        SaveViewPreference(updated =>
        {
            updated.WindowWidth = width;
            updated.WindowHeight = height;
            updated.WindowMaximized = maximized;
        });
    }

    /// <summary>
    /// Keeps the Logs page's Wrap lines choice for the next launch. Saved on its own, like the window size: it is a
    /// view preference, and <see cref="SaveSettings"/> would apply every setting and log a save for it.
    /// </summary>
    public void SaveLogWrap(bool wrap)
    {
        if (Settings.WrapLogLines == wrap)
        {
            return;
        }

        SaveViewPreference(updated => updated.WrapLogLines = wrap);
    }

    /// <summary>A view preference is saved without applying the settings or logging a save.</summary>
    private void SaveViewPreference(Action<LauncherSettings> change)
    {
        var updated = SettingsStore.Clone(Settings);
        change(updated);
        Settings = updated;
        try
        {
            _store.Save(updated);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Not worth stopping for: the window saves its size as it closes, and a full disk kept it from ever closing.
            Log.Write($"Couldn't save {Paths.Settings}: {exception.Message}");
        }
    }

    /// <summary>Saves the settings; once the launcher has started they also take effect (setup only saves them).</summary>
    public void SaveSettings(LauncherSettings updated)
    {
        var previous = Settings;
        _store.Save(updated);
        Settings = updated;
        if (_started)
        {
            Apply(updated, previous);
        }

        Log.Write("Settings saved");
        OnChanged();
    }

    private void Apply(LauncherSettings settings, LauncherSettings? previous)
    {
        Dlls.Configure(settings.Dlls);
        if (previous is not null && !SameJson(previous.Dlls, settings.Dlls))
        {
            CheckForUpdates();
        }

        if (previous is not null && !SameJson(previous.Backend, settings.Backend))
        {
            Log.Write("Backend settings changed, restarting it");
            _ = RestartBackendAsync(settingsChanged: true);
        }

        if (previous is not null && previous.Servers.DownloadServerAssets != settings.Servers.DownloadServerAssets)
        {
            ServerAssets.Reset();
            if (!settings.Servers.DownloadServerAssets)
            {
                var builds = settings.Builds.Select(build => build.Path).ToList();
                _ = Task.Run(() => ServerAssets.RemoveFrom(builds));
            }
        }

        // Which build each server hosts (Core-Launcher #18): the selected build's servers, then every build's extra ones.
        // A plan of other builds or switching turned off puts moved servers back on it as they next start. Running servers
        // keep their slots when the plan changes; only the slots of what it dropped stop (Core-Launcher #27).
        var plan = ServerPlan.For(settings);
        // Read outside the lock: the pool takes it (for each slot's build) while holding its own.
        var slots = Servers.Slots;
        IReadOnlyList<int> instances;
        lock (_gate)
        {
            if (!plan.SequenceEqual(_plan) || !settings.Servers.SwitchIdleServers)
            {
                _switcher.Clear();
            }

            _plan = plan;
            instances = _switcher.Assign(plan, slots);
        }

        Servers.Configure(instances, TimeSpan.FromSeconds(settings.Servers.ReadyTimeoutSeconds));
        // On a friend's backend the servers here host for theirs (Core-Launcher #6), under logins of their own
        // (ServerSettings.RemoteLoginFor), once it trusts this PC's IP.
        Servers.SetEnabled(settings.Servers.Enabled);
        if (previous is not null && ServersMove(previous.Backend, settings.Backend))
        {
            Log.Write("The servers' backend changed, restarting them");
            foreach (var slot in Servers.Slots.Where(slot => slot.ProcessId is not null))
            {
                Servers.Restart(slot.Instance);
            }
        }
    }

    /// <summary>Whether running servers log in to another backend now: between this PC's and a friend's, or another friend's.</summary>
    public static bool ServersMove(BackendSettings previous, BackendSettings current) =>
        previous.UseRemote != current.UseRemote
        || (current.UseRemote && !string.Equals(previous.Remote.Address.Trim(), current.Remote.Address.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Checks a friend's backend address without switching to it (Settings → Test connection).</summary>
    public async Task<RemoteBackendStatus> CheckRemoteAsync(string address, CancellationToken cancellation = default)
    {
        if (!BackendEndpoint.TryParse(address, out var endpoint, out var problem))
        {
            return new RemoteBackendStatus(false, problem);
        }

        var status = await RemoteBackendCheck.CheckAsync(_remoteCheck, endpoint, cancellation);
        Log.Write($"Checked {endpoint}: {status.Message}");
        return status;
    }

    /// <summary>The registration page of the active backend in use (local or friend's).</summary>
    public string? RegisterUrl => Backend.RegisterUrl ?? (BackendEndpoint.TryParse(Settings.Backend.Remote.Address, out var ep, out _) ? $"{ep.Url}/register" : null);

    /// <summary>
    /// The backend the player plays on: this PC's running one, or the friend's they chose; null while neither is known.
    /// </summary>
    public BackendEndpoint? PlayerBackend =>
        Backend.Endpoint ?? (Settings.Backend.UseRemote && BackendEndpoint.TryParse(Settings.Backend.Remote.Address, out var ep, out _) ? ep : null);

    /// <summary>Checks authentication requirements for the given username against the active backend.</summary>
    public async Task<AuthRequirements?> GetAuthRequirementsAsync(string username)
    {
        var endpoint = PlayerBackend;
        if (endpoint is null)
        {
            return null;
        }

        return await BackendAuthClient.GetAuthRequirementsAsync(_remoteCheck, endpoint, username);
    }
    /// <summary>
    /// Starts a client logged in as <paramref name="login"/> (the player's name when null), beside any already running;
    /// throws with a message for the user when it can't. One client per account: a second login would end the first
    /// one's session.
    /// </summary>
    public async Task PlayAsync(string? login = null, string? password = null)
    {
        try
        {
            await StartClientAsync(login, password);
        }
        finally
        {
            SetPlayStep(null);
        }
    }

    /// <summary>What Play is waiting for right now, for the window ("Checking for updates"); null while nobody pressed it.</summary>
    public string? PlayStep { get; private set; }

    /// <summary>A client's window came up.</summary>
    public void NoteWindow(ClientSession client)
    {
        client.Game.HasWindow = true;
        OnChanged();
    }

    private void SetPlayStep(string? step)
    {
        if (PlayStep != step)
        {
            PlayStep = step;
            OnChanged();
        }
    }

    private async Task StartClientAsync(string? login, string? password)
    {
        var settings = Settings;
        login = (login ?? settings.PlayerName).Trim();
        password = (password ?? (string.Equals(login, settings.PlayerName, StringComparison.OrdinalIgnoreCase) ? settings.Password : null))?.Trim();
        if (ClientFor(login) is not null)
        {
            throw new InvalidOperationException($"{login} is already in the game");
        }

        if (PasswordValidation.ValidateUsername(login) is { } userProblem)
        {
            throw new InvalidOperationException(userProblem);
        }

        var isDefaultCorePassword = string.Equals(password, LaunchArguments.Password, StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(password) && !isDefaultCorePassword &&
            PasswordValidation.Validate(password) is { } passwordProblem)
        {
            throw new InvalidOperationException(passwordProblem);
        }

        var build = settings.FindSelectedBuild() ?? throw new InvalidOperationException("Add a build first (Settings → Builds)");
        if (!KnownBuilds.CanPlay(build))
        {
            throw new InvalidOperationException(KnownBuilds.NotSupported(build, settings.AllowUnsupportedBuilds));
        }

        if (CheckingForUpdates)
        {
            SetPlayStep("Checking for updates");
            Update.GiveWay();
            await _updates;
        }

        if (Update.Stage == OwnUpdateStage.Restarting)
        {
            throw new InvalidOperationException("Core restarts with its new version. Press Play again in a moment");
        }

        if (!Backend.Running)
        {
            StartBackend();
        }

        if (Backend.State != BackendState.Ready)
        {
            SetPlayStep(settings.Backend.UseRemote ? "Connecting to the backend" : "Starting the backend");
        }

        if (!await Backend.WaitReadyAsync(BackendReadyTimeout) || Backend.Endpoint is not { } backend)
        {
            throw new InvalidOperationException(settings.Backend.UseRemote
                ? $"Can't play on {BackendDescription}: {Backend.Error ?? Backend.State.ToString()}"
                : $"Core-Backend isn't ready: {Backend.Error ?? "it is still starting. Wait until it is running, then press Play again"}");
        }

        SetPlayStep("Signing in");
        var requirements = await BackendAuthClient.GetAuthRequirementsAsync(_remoteCheck, backend, login);
        var passwordRequired = requirements?.PasswordRequired ?? false;

        string? effectivePassword = null;
        if (passwordRequired)
        {
            if (string.IsNullOrWhiteSpace(password) || isDefaultCorePassword)
            {
                if (requirements is { AccountExists: true, HasPassword: false, RequirePassword: true })
                {
                    throw new InvalidOperationException("This account was created before passwords were required. Please ask your server host for a Password Reset Link to secure your account.");
                }

                throw new InvalidOperationException("A password is required to log into this account.");
            }

            if (PasswordValidation.Validate(password, required: true) is { } requiredProblem)
            {
                throw new InvalidOperationException(requiredProblem);
            }

            effectivePassword = password;
            var authResult = await BackendAuthClient.AuthenticateAsync(_remoteCheck, backend, login, effectivePassword);
            if (!authResult.Succeeded && authResult.StatusCode != 0)
            {
                throw new InvalidOperationException(authResult.ErrorMessage);
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(password) && !isDefaultCorePassword)
            {
                if (PasswordValidation.Validate(password, required: false) is { } customProblem)
                {
                    throw new InvalidOperationException(customProblem);
                }

                effectivePassword = password;
                var authResult = await BackendAuthClient.AuthenticateAsync(_remoteCheck, backend, login, effectivePassword);
                if (!authResult.Succeeded && authResult.StatusCode != 0)
                {
                    throw new InvalidOperationException(authResult.ErrorMessage);
                }
            }
            else
            {
                effectivePassword = LaunchArguments.Password;
                // The launcher's login with the game's own credentials, so the backend records this PC's hardware id
                // before the game logs in without one (Core-Backend #390), and a ban or the host's Require hardware ID is
                // shown here with its reason. Any other answer is left to the game's own login, as before.
                var authResult = await BackendAuthClient.AuthenticateAsync(_remoteCheck, backend, login, effectivePassword);
                if (!authResult.Succeeded && authResult.StatusCode == (int)System.Net.HttpStatusCode.Forbidden)
                {
                    throw new InvalidOperationException(authResult.ErrorMessage);
                }
            }
        }

        var output = ClientLog(login);
        output.Write($"(launcher) --- {DateTime.Now:yyyy-MM-dd HH:mm:ss} ---");
        if (settings.Backend.UseRemote)
        {
            output.Write($"(launcher) Playing on {BackendDescription} ({backend.Url})");
        }

        WarnAboutSupport(build, output);
        if (KnownBuilds.OlderBackend(build, Backend.Status, settings.Backend.UseRemote) is { } older)
        {
            output.Write($"(launcher) {older}");
        }

        SetPlayStep("Starting the game");
        // Decryption (when on, for Arxan builds) runs inside Start and its first run takes a few seconds, so launch off the UI
        // thread; the decryptor marshals its progress to the UI through the Changed event.
        var gameStart = new GameStart($"Client {login}", build, build.ClientDlls, LaunchArguments.Client(build, backend, login, effectivePassword, ClientOptions.Switches(settings, build)), false, output, false);
        IDisposable? userPaks = null;
        var session = new ClientSession(login, await Task.Run(() =>
        {
            WritePurchaseFlow(build, backend);
            DeleteDamagedSaveTheWorld(build, output);
            userPaks = UserPaks.Place(build, line =>
            {
                Log.Write(line);
                output.Write($"(launcher) {line}");
            });
            try
            {
                return _launcher.Start(gameStart);
            }
            catch
            {
                userPaks?.Dispose();
                throw;
            }
        }));
        lock (_gate)
        {
            _clients.Add(session);
        }

        OnChanged();
        _ = session.Game.Finished.ContinueWith(_ =>
        {
            var crash = session.Game.Crash;
            var problem = crash is not null ? CrashMessage(build, crash) : session.Game.Exited.IsCompletedSuccessfully
                ? EarlyExitMessage(build, DateTime.UtcNow - session.Game.StartedAt, session.Game.Exited.Result)
                : null;
            session.Game.Dispose();
            userPaks?.Dispose();
            lock (_gate)
            {
                _clients.Remove(session);
            }

            OnChanged();
            if (problem is not null)
            {
                Log.Write($"{login}: {problem}");
                ClientFailed?.Invoke(problem, crash);
            }
        }, TaskScheduler.Default);
        _ = NoteLocalHttpsAsync(build, output);
    }

    /// <summary>
    /// Checks whether Windows trusts this PC's backend's https root when <paramref name="build"/> (the selected one when
    /// null) opens its purchase page over https (<see cref="PurchaseFlowConfig.SignInScheme"/>, 7.00 and later, Core-Backend
    /// #377). The game's browser refuses the page otherwise and the game only says "PageLoadFail", so the home page's
    /// status line says it before a purchase (MainViewModel) and a client's start logs it. Sets <see cref="LocalHttps"/>.
    /// </summary>
    public async Task<LocalTrustStatus?> CheckLocalHttpsAsync(BuildSettings? build = null, CancellationToken cancellation = default)
    {
        build ??= Settings.FindSelectedBuild();
        LocalTrustStatus? status = null;
        if (build is not null && Backend.LocalEndpoint is { } local && PurchaseFlowConfig.SignInScheme(local, build.Changelist) == "https")
        {
            try
            {
                var (checkedStatus, root) = await CertificateTrust.CheckAsync(local, cancellation);
                root?.Dispose();
                status = checkedStatus;
            }
            catch (Exception exception) when (exception is System.Security.Cryptography.CryptographicException or InvalidOperationException or IOException)
            {
                status = new LocalTrustStatus(LocalTrustState.NoBackend, $"Couldn't check the certificate ({exception.Message}).");
            }
        }

        if (LocalHttps != status)
        {
            LocalHttps = status;
            OnChanged();
        }

        return status;
    }

    /// <summary>
    /// Trusts the local backend's current https root in the current user's trusted roots, the same step Settings →
    /// Backend → Local https and the startup prompt run (Core-Backend #377, Core-Launcher #22). Checks the backend's
    /// current root first, so an outdated root is replaced. Returns false when there is no local https root, it is
    /// already trusted, or Windows' prompt was declined; the caller says why.
    /// </summary>
    public async Task<bool> TrustLocalHttpsAsync(CancellationToken cancellation = default)
    {
        if (Backend.LocalEndpoint is not { } local)
        {
            return false;
        }

        var (status, root) = await CertificateTrust.CheckAsync(local, cancellation);
        if (root is null || !status.CanTrust)
        {
            root?.Dispose();
            return false;
        }

        var thumbprint = root.Thumbprint;
        bool added;
        try
        {
            // The check above can take seconds; a player who backed out meanwhile (the startup prompt closed) gets no
            // Windows trust dialog afterwards.
            cancellation.ThrowIfCancellationRequested();
            added = CertificateTrust.Trust(root);
        }
        finally
        {
            root.Dispose();
        }

        Log.Write(added ? $"Trusted the local backend's root certificate ({thumbprint}) for the current user"
            : "The local backend's root certificate wasn't trusted (Windows' prompt was declined)");
        await CheckLocalHttpsAsync(cancellation: cancellation);
        return added;
    }

    /// <summary>
    /// What decides the firewall rules hosting needs (<see cref="HostingFirewall.Plan"/>): the servers this PC hosts and
    /// for whom, and this PC's backend's network settings, its remote access as the running backend last said it
    /// (<see cref="BackendHost.RemoteAccess"/>), else as its files say. <paramref name="assumeRemoteAccess"/> plans as if
    /// remote access were on, for Settings' button when the launcher can't tell (a backend it doesn't run).
    /// </summary>
    public FirewallInputs FirewallInputsFor(LauncherSettings settings, bool assumeRemoteAccess = false)
    {
        BackendNetwork? own = null;
        var port = settings.Backend.Port;
        if (!settings.Backend.UseRemote)
        {
            var target = TargetFor(settings.Backend);
            own = target.Start ? BackendNetwork.Read(target.DataFolder, target.Folder) : BackendNetwork.Read(settings.Backend.DataFolder, null);
            if (Backend.RemoteAccess is { } said && Backend.Target.Start)
            {
                own = own with { RemoteAccess = said };
            }

            if (assumeRemoteAccess)
            {
                own = own with { RemoteAccess = true };
            }

            if (!Backend.Target.Remote && Backend.Port is { } live && live > 0)
            {
                port = live;
            }
        }

        return new FirewallInputs(settings.Servers.Enabled, ServerPlan.For(settings).Count, settings.Backend.UseRemote, own, port, WindowsFirewall.ConnectedProfiles());
    }

    /// <summary>
    /// Works out the rules hosting needs right now and reads whether Windows Firewall has them (reading needs no
    /// elevation). Sets <see cref="Firewall"/> unless <paramref name="assumeRemoteAccess"/>.
    /// </summary>
    public async Task<HostingFirewallStatus> CheckFirewallAsync(bool assumeRemoteAccess = false)
    {
        var settings = Settings;
        var status = await Task.Run(() =>
        {
            var plan = HostingFirewall.Plan(FirewallInputsFor(settings, assumeRemoteAccess));
            var state = WindowsFirewall.Read();
            return new HostingFirewallStatus(plan, state, plan.IsEmpty || (state is not null && HostingFirewall.Covers(state.Rules, plan)));
        });

        if (!assumeRemoteAccess)
        {
            Firewall = status;
            OnChanged();
        }

        return status;
    }

    /// <summary>
    /// Adds <paramref name="plan"/>'s rules in one elevated step (one UAC prompt), replacing the group's earlier ones.
    /// Only ever called after the player chose it (the prompt or Settings). False when the prompt was declined or it failed.
    /// </summary>
    public async Task<bool> OpenFirewallAsync(FirewallPlan plan, CancellationToken cancellation = default)
    {
        if (plan.IsEmpty)
        {
            return false;
        }

        cancellation.ThrowIfCancellationRequested();
        Log.Write($"Firewall: adding inbound rules ({HostingFirewall.ProfileArgument(plan.Profiles)}): {string.Join("; ", plan.Rules.Select(rule => rule.Describe()))}");
        var done = await WindowsFirewall.RunElevatedAsync(HostingFirewall.AddScript(plan), cancellation);
        Log.Write(done ? "Firewall: rules added" : "Firewall: rules not added (the Windows prompt was declined or the change failed)");
        await CheckFirewallAsync();
        return done;
    }

    /// <summary>Removes every rule of <see cref="HostingFirewall.Group"/> in one elevated step. False when declined or it failed.</summary>
    public async Task<bool> RemoveFirewallRulesAsync(CancellationToken cancellation = default)
    {
        var done = await WindowsFirewall.RunElevatedAsync(HostingFirewall.RemoveScript(), cancellation);
        Log.Write(done ? $"Firewall: removed the {HostingFirewall.Group} rules" : "Firewall: rules not removed (the Windows prompt was declined or the change failed)");
        await CheckFirewallAsync();
        return done;
    }

    /// <summary>
    /// A client's start notes in its log and Launcher.log whether its purchase page can open at the local backend's https
    /// (<see cref="CheckLocalHttpsAsync"/>): a report with either log then says which step the Store's "PageLoadFail" is.
    /// </summary>
    private async Task NoteLocalHttpsAsync(BuildSettings build, LogChannel output)
    {
        try
        {
            if (await CheckLocalHttpsAsync(build, _shutdown.Token) is not { } status || Backend.LocalEndpoint is not { } local)
            {
                return;
            }

            if (LocalCertificateTrust.PurchasePageWarning(status, local.Port) is { } warning)
            {
                output.Write($"(launcher) {warning}");
                Log.Write($"Local https for {build.Name}: {status.State}. {status.Message}");
            }
            else
            {
                Log.Write($"Local https for {build.Name}: Windows trusts the backend's root, so the purchase page can open at https://127.0.0.1:{local.Port}");
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The launcher is closing.
        }
    }

    /// <summary>
    /// Starts the log with a note when Core doesn't fully support the build: its support is in progress, or it is
    /// unsupported (which only gets this far with Allow unsupported builds on, or the Core DLLs turned on by hand).
    /// And when another project's DLL is beside its exe.
    /// </summary>
    private static void WarnAboutSupport(BuildSettings build, LogChannel output)
    {
        if (KnownBuilds.SupportWarning(build) is { } warning)
        {
            output.Write($"(launcher) {warning}");
        }

        // The players send this log when the start fails.
        if (ForeignDlls.Problem(build) is { } dlls)
        {
            output.Write($"(launcher) {dlls}");
        }
    }

    /// <summary>
    /// Points the Store's purchase page at the backend in the build's NoRedist\DefaultGame.ini (<see cref="PurchaseFlowConfig"/>):
    /// the game reads it on the front end's first frame (3.1 RegisterForEpicPurchasingDisplay, 0xD496C0), before the
    /// backend's hotfix can set it, and a cooked build ignores the saved Game.ini (Core-Backend #244). And the page's
    /// single sign-on at the backend, in NoRedist\DefaultEngine.ini (Core-Backend #248). For a build after 6.00 both
    /// files also go in a pak (<see cref="ConfigPak"/>), as 6.20 and later read no loose .ini (Core-Backend #355).
    /// </summary>
    private void WritePurchaseFlow(BuildSettings build, BackendEndpoint backend)
    {
        var path = PurchaseFlowConfig.GameIniPath(build.Path);
        var url = PurchaseFlowConfig.Url(backend);
        try
        {
            if (PurchaseFlowConfig.Write(path, url))
            {
                Log.Write($"Wrote {path}: the Store's purchase page is {url}");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The client still starts; buying V-Bucks or the Starter Pack opens Epic's page, which is black.
            Log.Write($"Couldn't write the purchase page to {path} ({exception.Message}); the Store's V-Bucks packs will open a black page");
        }

        // The page's single sign-on (Core-Backend #248): Protocol://RedirectUrl/exchange is the backend's.
        var engineIni = PurchaseFlowConfig.EngineIniPath(build.Path);
        var identity = PurchaseFlowConfig.IdentityEntries(backend, build.Changelist);
        var removals = PurchaseFlowConfig.IdentityRemovals(build.Changelist);
        try
        {
            if (PurchaseFlowConfig.Write(engineIni, PurchaseFlowConfig.IdentitySection, identity, removals))
            {
                Log.Write($"Wrote {engineIni}: the purchase page signs in at {PurchaseFlowConfig.SignInScheme(backend, build.Changelist)}://{identity[^1].Value}/exchange");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The flow's sign-on opens Epic's accounts site, and the Store shows "A PROBLEM OCCURRED".
            Log.Write($"Couldn't write the purchase page's sign-in to {engineIni} ({exception.Message}); the Store's V-Bucks packs may not open");
        }

        // From 6.20 at the latest the game reads no loose .ini, so the same text goes in a pak (Core-Backend #355).
        var paks = ServerAssets.PaksFolder(build.Path);
        if (!ConfigPak.Applies(build.Changelist) || !Directory.Exists(paks))
        {
            return;
        }

        try
        {
            var files = ConfigPak.Files(IniBytes(path, PurchaseFlowConfig.Merge("", url)),
                IniBytes(engineIni, PurchaseFlowConfig.Merge("", PurchaseFlowConfig.IdentitySection, identity, removals)),
                System.Text.Encoding.UTF8.GetBytes(PurchaseFlowConfig.Merge("", url)));
            if (ConfigPak.Write(paks, files, ServerAssets.SignsPaks(paks)))
            {
                Log.Write($"Wrote {ConfigPak.PakPath(paks)}: this build reads no loose .ini, so the pak carries the purchase page {url}");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A game still running from this build holds the pak open; the next start writes it.
            Log.Write($"Couldn't write {ConfigPak.PakPath(paks)} ({exception.Message}); the Store's V-Bucks packs may open Epic's page");
        }
    }

    /// <summary>The loose file's bytes as written, or <paramref name="fallback"/> in UTF-8 when it can't be read.</summary>
    private static byte[] IniBytes(string path, string fallback)
    {
        try
        {
            if (File.Exists(path))
            {
                return File.ReadAllBytes(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return System.Text.Encoding.UTF8.GetBytes(fallback);
    }

    public void StopClient(string login) => ClientFor(login)?.Game.Terminate();

    /// <summary>Ends every game the launcher started and waits until they are gone.</summary>
    public async Task StopClientsAsync()
    {
        var clients = Clients;
        foreach (var client in clients)
        {
            client.Game.Terminate();
        }

        await Task.WhenAny(Task.WhenAll(clients.Select(client => client.Game.Finished)), Task.Delay(ShutdownTimeout));
    }

    public async ValueTask DisposeAsync()
    {
        Log.Write("Shutting down");
        _shutdown.Cancel();
        await RichPresence.DisposeAsync();
        await _updates;
        if (await _updating.WaitAsync(ShutdownTimeout))
        {
            _updating.Release();
        }

        await Servers.StopAllAsync(ShutdownTimeout);
        await StopClientsAsync();
        lock (_gate)
        {
            _clients.RemoveAll(client => client.Game.Finished.IsCompleted);
        }

        await _serverLogRelay.DisposeAsync();
        await Backend.DisposeAsync();
        Servers.Dispose();
        _sessions.Dispose();
        _demand.Dispose();
        _remoteCheck.Dispose();
        _region.Dispose();
        _http.Dispose();
        _job.Dispose();
        UserPaks.TakeAwayLeftovers(gamesEnded: true);
        Log.Write("Stopped");
        Log.Dispose();
        BackendLog.Dispose();
    }

    private void OnChanged() => Changed?.Invoke();

    private void OnBackendChanged()
    {
        OnChanged();
        if (Backend.State == BackendState.Ready)
        {
            Servers.Wake();
        }
    }

    /// <summary>Whether the selected build has Creative (7.00 on, Core-Launcher #20): its Battle Royale servers host Creative parties too.</summary>
    public bool BuildHasCreative => Settings.FindSelectedBuild() is { } build && KnownBuilds.HasCreative(build.Changelist);

    /// <summary>The playlists the selected build plays on servers of their own (The Combine on 10.40 and later, Creative on 12.00 and later, Party Royale on 12.50 and later, the Zero Crisis Finale on 16.00 and 16.10).</summary>
    public IReadOnlyList<PlaylistServer> BuildPlaylistServers =>
        Settings.FindSelectedBuild() is { } build ? KnownBuilds.PlaylistServersOf(build.Changelist) : [];

    /// <summary>Whether the selected build has Battle Royale, so some servers host it.</summary>
    public bool BuildHasBattleRoyale => Settings.FindSelectedBuild() is { } build && KnownBuilds.HasBattleRoyale(build.Changelist);

    /// <summary>Whether any server hosts Battle Royale: the selected build's, or another build's extra servers (Core-Launcher #18).</summary>
    public bool AnyBattleRoyale
    {
        get
        {
            lock (_gate)
            {
                return BuildHasBattleRoyale || _plan.Any(assignment => assignment.BattleRoyale);
            }
        }
    }

    /// <summary>
    /// What server <paramref name="instance"/> starts as (<see cref="ServerPlan"/>): the build it was moved to by Switch idle
    /// servers, otherwise its entry of the plan; null for a slot outside the plan.
    /// </summary>
    public ServerAssignment? ServerAssignment(int instance)
    {
        lock (_gate)
        {
            return _switcher.Assignment(instance);
        }
    }

    /// <summary>
    /// What <paramref name="slot"/> hosts now: the build, mode and playlist its running server was started with, otherwise
    /// <see cref="ServerAssignment(int)"/>. The Servers page shows this, so a card shows its own server (Core-Launcher #27).
    /// </summary>
    public ServerAssignment? ServerHosting(ServerSlotView slot)
    {
        lock (_gate)
        {
            return _switcher.Hosting(slot);
        }
    }

    /// <summary>Whether <paramref name="slot"/>'s server hosts Battle Royale now (<see cref="ServerHosting"/>).</summary>
    public bool HostsBattleRoyale(ServerSlotView slot) => ServerHosting(slot)?.BattleRoyale ?? HostsBattleRoyale(slot.Instance);

    /// <summary>
    /// Restarts the servers that still run another build than their slot is planned for: after another build is picked,
    /// a running server keeps its slot and its old build (<see cref="ServerSwitcher.Assign"/>) until it starts again.
    /// </summary>
    public void MoveServersToTheirBuild()
    {
        foreach (var instance in ServersElsewhere())
        {
            Servers.Restart(instance);
        }
    }

    /// <summary>The servers that host another build or mode than they will after their next start.</summary>
    public IReadOnlyList<int> ServersElsewhere()
    {
        // Read outside the lock: the pool takes it while holding its own.
        var slots = Servers.Slots;
        lock (_gate)
        {
            return _switcher.Elsewhere(slots);
        }
    }

    /// <summary>The build server <paramref name="instance"/> hosts; null when the settings have no such build.</summary>
    public BuildSettings? ServerBuild(int instance) => ServerBuild(Settings, ServerAssignment(instance));

    private static BuildSettings? ServerBuild(LauncherSettings settings, ServerAssignment? assignment) =>
        assignment is null ? settings.FindSelectedBuild()
        : settings.Builds.FirstOrDefault(build => string.Equals(build.Name, assignment.Build, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether server <paramref name="instance"/> hosts Battle Royale (<see cref="ServerSettings.BattleRoyaleInstances"/>, or another build's extra servers).</summary>
    public bool HostsBattleRoyale(int instance) => ServerAssignment(instance)?.BattleRoyale ?? (BuildHasBattleRoyale && Settings.Servers.HostsBattleRoyale(instance));

    /// <summary>
    /// Settings → Servers, Switch idle servers (Core-Launcher #18): after each pool tick, moves an idle server to a build
    /// whose players wait for one, by the backend's GET /core/api/demand, and restarts it on that build.
    /// </summary>
    private void SwitchIdleServer()
    {
        var settings = Settings;
        if (!settings.Servers.SwitchIdleServers || !Servers.Enabled || _starter.Backend() is not { } backend)
        {
            return;
        }

        // Decide runs with no demand too, so a server's idle time is counted before players wait (Core-Launcher #23).
        var demand = _demand.Current(backend);

        // Read outside the lock: the pool takes it (for each slot's build) while holding its own.
        var slots = Servers.Slots;
        var players = slots.ToDictionary(slot => slot.Instance, slot => slot.State == ServerState.Ready ? _starter.Players(slot.Instance, slot.Ports) : null);
        ServerSwitch? move;
        lock (_gate)
        {
            if (_switching)
            {
                return;
            }

            move = _switcher.Decide(slots, slot => players.GetValueOrDefault(slot.Instance), demand, wanted => ServerPlan.Resolve(settings, wanted));
            _switching = move is not null;
        }

        if (move is null)
        {
            return;
        }

        try
        {
            Log.Write($"Server {move.Instance}: idle, moving it from {Describe(move.From)} to {Describe(move.To)}, whose players are waiting for a server");
            ServerLog(move.Instance).Write($"(launcher) Moving to {Describe(move.To)}: its players are waiting for a server (Settings → Servers, Switch idle servers)");
            Servers.Restart(move.Instance);
        }
        finally
        {
            lock (_gate)
            {
                _switching = false;
            }
        }

        OnChanged();
    }

    private static string Describe(ServerAssignment assignment) =>
        $"{assignment.Build} ({(assignment.Playlist is { } playlist ? playlist.Name : assignment.BattleRoyale ? "Battle Royale" : "Save the World")})";

    private static bool SameJson<T>(T left, T right) => JsonSerializer.Serialize(left) == JsonSerializer.Serialize(right);

    private sealed class ServerStarter(LauncherHost host) : IServerStarter
    {
        public string? Blocker() => Blocker(host.Settings.FindSelectedBuild());

        /// <summary>Why the server of slot <paramref name="instance"/> can't start now: its build's (Core-Launcher #18).</summary>
        public string? Blocker(int instance) => Blocker(host.ServerBuild(instance));

        public string? BootBeside(int booting) => BootRoom.Refusal(PcResources.Read(host.Clients.Count), booting);

        public string? FailureHint(int instance)
        {
            var build = host.ServerBuild(instance);
            if (build is not null)
            {
                host.ServerAssets.Doubt(build.Path);
            }

            return BootRoom.LowMemory(PcResources.Read(host.Clients.Count)) ?? (build is null ? null : BuildCheck.Problem(build));
        }

        public string? BuildFolder(int instance) => host.ServerBuild(instance)?.Path;

        private string? Blocker(BuildSettings? build)
        {
            if (build is null)
            {
                return "no build (Settings → Builds)";
            }

            if (!KnownBuilds.CanHost(build))
            {
                return KnownBuilds.NotSupported(build, host.Settings.AllowUnsupportedBuilds);
            }

            if (host.CheckingForUpdates)
            {
                return "checking for updates";
            }

            // The build's server assets pak goes in before its first server boots; failures are logged, never blocking.
            if (host.ServerAssets.Pending(build.Path, build.Changelist, host.Settings.Servers.DownloadServerAssets, host._shutdown.Token) is { } assets)
            {
                return assets;
            }

            if (Backend() is not { } backend)
            {
                return host.Settings.Backend.UseRemote ? $"waiting for {host.BackendDescription}" : "waiting for the backend";
            }

            // A friend's backend answers GET /core/api/sessions only to the PCs it trusts to host (Core-Backend #125):
            // ask it first, so a refusal shows here instead of as servers that fail to log in.
            if (host.Settings.Backend.UseRemote)
            {
                switch (host._sessions.Access(backend))
                {
                    case HostingAccess.Refused:
                        return RefusalMessage(host.BackendDescription);
                    case HostingAccess.Unknown:
                        return $"asking {host.BackendDescription} whether this PC may host for it";
                }
            }

            // The servers' region is the backend's first Server Region (Core-Launcher #8): ask it before the first starts.
            return host._region.Region(backend) is null
                ? $"asking {(host.Settings.Backend.UseRemote ? host.BackendDescription : "the backend")} for its Server Regions"
                : null;
        }

        /// <summary>
        /// The backend the servers log in to: this PC's, or the friend's in use. The one the settings name, not the previous
        /// one while a switch restarts the backend.
        /// </summary>
        public BackendEndpoint? Backend()
        {
            var settings = host.Settings.Backend;
            if (host.Backend.Endpoint is not { } endpoint || host.Backend.Target.Remote != settings.UseRemote)
            {
                return null;
            }

            return !settings.UseRemote || (BackendEndpoint.TryParse(settings.Remote.Address, out var friend, out _) && friend == endpoint) ? endpoint : null;
        }

        public IServerInstance Start(int instance)
        {
            var settings = host.Settings;
            var build = host.ServerBuild(instance) ?? throw new InvalidOperationException("Its build isn't in Settings → Builds any more");
            var battleRoyale = host.HostsBattleRoyale(instance);
            var playlist = battleRoyale ? host.ServerAssignment(instance)?.Playlist : null;
            var backend = Backend() ?? throw new InvalidOperationException("The backend isn't ready");
            lock (host._gate)
            {
                host._switcher.Started(instance, new ServerAssignment(build.Name, battleRoyale, playlist));
                host._serverReleases[instance] = host.Dlls.ReleaseTag;
            }

            // The admin panel's first Server Region (Core-Backend #142), NA when none is ticked; a build's own -McpRegion wins.
            var region = host._region.Region(backend) ?? BackendRegion.DefaultRegion;
            var arguments = LaunchArguments.Server(build, backend, ServerLogin(settings, instance), battleRoyale, region, playlist);
            var output = host.ServerLog(instance);
            output.Write($"(launcher) --- {DateTime.Now:yyyy-MM-dd HH:mm:ss} ---");
            output.Write($"(launcher) {build.Name}, {(battleRoyale ? "Battle Royale" : "Save the World")}");
            if (playlist is not null)
            {
                output.Write($"(launcher) {playlist.Name} only ({playlist.Playlist}), {(playlist.MapUrl is { } map ? $"on its own map {map}" : $"with {playlist.ServerSwitch}")}");
            }
            if (settings.Backend.UseRemote)
            {
                output.Write($"(launcher) Hosting for {host.BackendDescription} ({backend.Url}) as {ServerLogin(settings, instance)}");
            }

            output.Write(KnownBuilds.OwnServerRegion(build.ServerArguments) is { } own
                ? $"(launcher) Region {own}: the build's own -McpRegion (Settings → Builds)"
                : $"(launcher) Region {region}: the backend's first Server Region (admin panel → Matchmaking), NA when none is ticked");

            if (host.ServerAssets.Status is { Length: > 0 } assets)
            {
                output.Write($"(launcher) Server assets: {assets}");
            }

            WarnAboutSupport(build, output);
            if (!battleRoyale)
            {
                host.DeleteDamagedSaveTheWorld(build, output);
                if (KnownBuilds.LacksSaveTheWorld(build))
                {
                    output.Write($"(launcher) {KnownBuilds.SaveTheWorldMissing(build)}");
                }
            }

            WriteServerConfig();
            host.UserPaks.TakeAwayLeftovers();
            return host._launcher.Start(new GameStart($"Server {instance}", build, build.ServerDlls, arguments, true, output, false));
        }

        private void WriteServerConfig()
        {
            try
            {
                if (ServerConfig.WriteEngineIni(host.Paths.ServerSaved))
                {
                    host.Log.Write($"Wrote {ServerConfig.EngineIniPath(host.Paths.ServerSaved)}: servers run without XMPP");
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The server still starts; its failed XMPP connection keeps a core busy (CoreV2 #109).
                host.Log.Write($"Couldn't write the servers' Engine.ini ({exception.Message}); they will try XMPP and keep a core busy");
            }
        }

        public SessionCheck Session(int instance, DateTimeOffset startedAt, IReadOnlyList<int> ports) =>
            Backend() is { } backend
                ? host._sessions.Check(backend, ServerLogin(host.Settings, instance), startedAt, ports)
                : SessionCheck.Pending;

        public SessionPlayers? Players(int instance, IReadOnlyList<int> ports) =>
            Backend() is { } backend ? host._sessions.Players(backend, ServerLogin(host.Settings, instance), ports) : null;
    }
}
