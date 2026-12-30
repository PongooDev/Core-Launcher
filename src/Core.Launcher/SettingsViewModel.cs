using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly LauncherHost _host;
    private readonly Action<bool> _finished;

    /// <summary>The settings as they were when the page opened.</summary>
    private readonly LauncherSettings _opened;

    /// <param name="finished">Called with true after a save, false after the changes are discarded.</param>
    public SettingsViewModel(LauncherHost host, Action<bool> finished)
    {
        _host = host;
        _finished = finished;
        Settings = SettingsStore.Clone(host.Settings);
        _opened = SettingsStore.Clone(Settings);
        foreach (var build in Settings.Builds)
        {
            Builds.Add(new BuildEditor(build));
        }

        SelectedBuild = Builds.FirstOrDefault(build => build.Settings.Name == Settings.SelectedBuild) ?? Builds.FirstOrDefault();
        foreach (var remote in Settings.Backend.SavedRemotes)
        {
            SavedRemotes.Add(remote);
        }

        ShowAdvanced = Settings.Backend.Source == BackendSource.External || (SelectedBuild is { } picked && KnownBuilds.IsKnown(picked.Settings.Changelist) && KnownBuilds.HasCoreOff(picked.Settings));
        RemoteAdmin = new RemoteAdminViewModel(host.RemoteAdminHttp, () => host.Backend.LocalEndpoint);
        _ = RefreshCertificateTrustAsync();
        _ = RefreshFirewallAsync();
        _ = RemoteAdmin.RefreshAsync();
    }

    /// <summary>The own backend's admin panel on other devices.</summary>
    public RemoteAdminViewModel RemoteAdmin { get; }

    /// <summary>The OS and .NET the launcher runs on, for a bug report.</summary>
    public string Runtime { get; } = $"{RuntimeInformation.OSDescription} · .NET {Environment.Version}";

    /// <summary>Friends' backends saved in the settings (the same objects, so edits and removals save with the rest).</summary>
    public ObservableCollection<RemoteBackend> SavedRemotes { get; } = [];

    [ObservableProperty]
    public partial RemoteBackend? SelectedSavedRemote { get; set; }

    [ObservableProperty]
    public partial string RemoteCheckMessage { get; set; } = "";

    [ObservableProperty]
    public partial bool RemoteCheckFailed { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestRemoteCommand))]
    public partial bool TestingRemote { get; set; }

    public bool BackendOwn
    {
        get => !Settings.Backend.UseRemote;
        set => SetUseRemote(!value);
    }

    public bool BackendRemote
    {
        get => Settings.Backend.UseRemote;
        set => SetUseRemote(value);
    }

    private void SetUseRemote(bool remote)
    {
        if (Settings.Backend.UseRemote == remote)
        {
            return;
        }

        Settings.Backend.UseRemote = remote;
        OnPropertyChanged(nameof(BackendOwn));
        OnPropertyChanged(nameof(BackendRemote));
    }

    public string RemoteName
    {
        get => Settings.Backend.Remote.Name;
        set
        {
            Settings.Backend.Remote.Name = value.Trim();
            OnPropertyChanged();
        }
    }

    public string RemoteAddress
    {
        get => Settings.Backend.Remote.Address;
        set
        {
            Settings.Backend.Remote.Address = value.Trim();
            OnPropertyChanged();
            RemoteCheckMessage = "";
        }
    }

    partial void OnSelectedSavedRemoteChanged(RemoteBackend? value)
    {
        if (value is null)
        {
            return;
        }

        RemoteName = value.Name;
        RemoteAddress = value.Address;
        BackendRemote = true;
    }

    [RelayCommand(CanExecute = nameof(CanTestRemote))]
    private async Task TestRemoteAsync()
    {
        TestingRemote = true;
        RemoteCheckFailed = false;
        RemoteCheckMessage = "Checking…";
        try
        {
            var status = await _host.CheckRemoteAsync(RemoteAddress);
            RemoteCheckFailed = !status.Reachable;
            RemoteCheckMessage = status.Reachable ? $"{status.Message}. You can play on it." : status.Message;
        }
        finally
        {
            TestingRemote = false;
        }
    }

    private bool CanTestRemote() => !TestingRemote;

    /// <summary>Adds the friend's backend being edited to the saved list, or updates the saved one with its name.</summary>
    [RelayCommand]
    private void SaveRemoteToList()
    {
        if (!BackendEndpoint.TryParse(RemoteAddress, out _, out var problem))
        {
            RemoteCheckFailed = true;
            RemoteCheckMessage = problem;
            return;
        }

        var key = RemoteName.Length > 0 ? RemoteName : RemoteAddress;
        var saved = SavedRemotes.FirstOrDefault(remote => string.Equals(remote.DisplayName, key, StringComparison.OrdinalIgnoreCase));
        if (saved is null)
        {
            saved = Settings.Backend.Remote.Copy();
            Settings.Backend.SavedRemotes.Add(saved);
            SavedRemotes.Add(saved);
        }
        else
        {
            saved.Name = RemoteName;
            saved.Address = RemoteAddress;
        }

        RemoteCheckFailed = false;
        RemoteCheckMessage = $"{saved.DisplayName} is in your list; pick it on Home to switch to it. Save to keep it.";
    }

    [RelayCommand]
    private void RemoveSavedRemote()
    {
        if (SelectedSavedRemote is not { } remote)
        {
            return;
        }

        Settings.Backend.SavedRemotes.Remove(remote);
        SavedRemotes.Remove(remote);
        SelectedSavedRemote = null;
    }

    // The local backend's https root, for buying V-Bucks on 7.00 and later (Core-Backend #377, LocalCertificateTrust).
    // Off until the user clicks Trust; Windows asks them to confirm each add and remove. Only for their own backend.
    [ObservableProperty]
    public partial string CertificateTrustMessage { get; set; } = "Checking…";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TrustLocalCertificateCommand))]
    public partial bool CanTrustCertificate { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveLocalCertificateCommand))]
    public partial bool CanRemoveCertificate { get; set; }

    [ObservableProperty]
    public partial bool CertificateTrusted { get; set; }

    private async Task RefreshCertificateTrustAsync()
    {
        try
        {
            var (status, root) = await _host.CertificateTrust.CheckAsync(_host.Backend.LocalEndpoint);
            root?.Dispose();
            CertificateTrustMessage = status.Message;
            CertificateTrusted = status.State == LocalTrustState.Trusted;
            CanTrustCertificate = status.CanTrust && root is not null;
            CanRemoveCertificate = status.CanRemove;
        }
        catch (Exception exception) when (exception is System.Security.Cryptography.CryptographicException or InvalidOperationException or IOException)
        {
            CertificateTrustMessage = $"Couldn't check the certificate ({exception.Message}).";
            CanTrustCertificate = false;
        }
    }

    [RelayCommand]
    private Task CheckCertificateTrustAsync() => RefreshCertificateTrustAsync();

    [RelayCommand(CanExecute = nameof(CanTrustCertificate))]
    private async Task TrustLocalCertificateAsync()
    {
        var added = await _host.TrustLocalHttpsAsync();
        await RefreshCertificateTrustAsync();
        if (!added)
        {
            CertificateTrustMessage = "Not trusted: Windows didn't add it (the prompt was declined).";
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemoveCertificate))]
    private async Task RemoveLocalCertificateAsync()
    {
        var removed = _host.CertificateTrust.RemoveAll();
        _host.Log.Write($"Removed {removed} Core local root certificate(s) from the current user's trusted roots");
        await RefreshCertificateTrustAsync();
    }

    // Windows Firewall rules for hosting for other PCs (Core-Backend #538, HostingFirewall): opened only by the player,
    // in one administrator prompt, and removable here.
    [ObservableProperty]
    public partial string FirewallMessage { get; set; } = "Checking…";

    [ObservableProperty]
    public partial bool FirewallOpen { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFirewallCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveFirewallRulesCommand))]
    public partial bool FirewallBusy { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveFirewallRulesCommand))]
    public partial bool HasFirewallRules { get; set; }

    private bool CanOpenFirewall => !FirewallBusy;

    private bool CanRemoveFirewall => !FirewallBusy && HasFirewallRules;

    private async Task RefreshFirewallAsync()
    {
        try
        {
            var status = await _host.CheckFirewallAsync();
            FirewallMessage = status.Message;
            FirewallOpen = status.Covered && !status.Plan.IsEmpty;
            HasFirewallRules = status.HasRules;
        }
        catch (Exception exception)
        {
            FirewallMessage = $"Couldn't check Windows Firewall ({exception.Message}).";
        }
    }

    [RelayCommand]
    private Task CheckFirewallAsync() => RefreshFirewallAsync();

    /// <summary>
    /// Opens the ports hosting for other PCs needs now; when nothing does yet (remote access off, or a backend the launcher
    /// doesn't run and so can't ask), the ones it would need with remote access on.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenFirewall))]
    private async Task OpenFirewallAsync()
    {
        FirewallBusy = true;
        try
        {
            var status = await _host.CheckFirewallAsync();
            if (status.Plan.IsEmpty)
            {
                status = await _host.CheckFirewallAsync(assumeRemoteAccess: true);
            }

            if (status.Plan.IsEmpty)
            {
                FirewallMessage = "Nothing to open: turn on Host servers (saved), or remote access in your backend's admin panel, first.";
                return;
            }

            var opened = await _host.OpenFirewallAsync(status.Plan);
            await RefreshFirewallAsync();
            if (!opened)
            {
                FirewallMessage = "Not opened: Windows didn't add the rules (the administrator prompt was declined, or the change failed).";
            }
        }
        finally
        {
            FirewallBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemoveFirewall))]
    private async Task RemoveFirewallRulesAsync()
    {
        FirewallBusy = true;
        try
        {
            var removed = await _host.RemoveFirewallRulesAsync();
            await RefreshFirewallAsync();
            if (!removed)
            {
                FirewallMessage = "Not removed: the administrator prompt was declined, or the change failed.";
            }
        }
        finally
        {
            FirewallBusy = false;
        }
    }

    public LauncherSettings Settings { get; }

    public ObservableCollection<BuildEditor> Builds { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBuild))]
    public partial BuildEditor? SelectedBuild { get; set; }

    /// <summary>The selected build's "Your paks" list (<see cref="UserPaksViewModel"/>).</summary>
    [ObservableProperty]
    public partial UserPaksViewModel? UserPaks { get; set; }

    partial void OnSelectedBuildChanged(BuildEditor? value) => UserPaks = value is null ? null : new UserPaksViewModel(_host.UserPaks, value.Settings);

    [ObservableProperty]
    public partial string Message { get; set; } = "";

    /// <summary>The "Advanced" part of every tab. Open from the start when something in it was changed.</summary>
    [ObservableProperty]
    public partial bool ShowAdvanced { get; set; }

    /// <summary>0 Builds, 1 Core DLLs, 2 Backend, 3 Servers, 4 Look and sound, 5 About.</summary>
    [ObservableProperty]
    public partial int SelectedTab { get; set; }

    public bool HasBuild => SelectedBuild is not null;

    public static string UnsupportedBuildsHint =>
        $"Core supports {KnownBuilds.SupportSummary}; those play and host without this. With this on, other builds get Core's defaults (the Core DLLs and -httpproxy) and can play and host, but they may not work. Builds whose Core options you've set yourself keep them.";

    /// <summary>
    /// Turning it on gives every unsupported build that still has every Core option off Core's defaults; turning it off
    /// takes them back off the builds that still have them unchanged. Builds set up by hand keep their settings.
    /// </summary>
    public bool AllowUnsupportedBuilds
    {
        get => Settings.AllowUnsupportedBuilds;
        set
        {
            if (value == Settings.AllowUnsupportedBuilds)
            {
                return;
            }

            var changed = KnownBuilds.SetAllowUnsupported(Settings, value);
            foreach (var editor in Builds.Where(editor => changed.Contains(editor.Settings)))
            {
                editor.Refresh();
            }

            OnPropertyChanged();
            var names = string.Join(", ", changed.Select(build => build.Name));
            Message = changed.Count == 0 ? ""
                : value ? $"Turned on Core's defaults for {names}. Save to keep them."
                : $"Took Core's defaults back off {names}. Save to keep it.";
        }
    }

    public static string EacSplashHint =>
        "Shows the launch window real Fortnite had from 3.2: the build's own EasyAntiCheat splash image and a progress bar, until the game's window opens. It only shows for builds that include the splash (3.2 and later). Core doesn't run EasyAntiCheat.";

    public bool ShowEacSplash
    {
        get => Settings.ShowEacSplash;
        set
        {
            Settings.ShowEacSplash = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Settings → Builds, Building edits.</summary>
    public static string BuildingEditsHint =>
        "Letting go of the select or the reset button confirms the edit. Press Save, then Play: a game that is already running doesn't change.";

    public bool EditOnRelease
    {
        get => Settings.EditOnRelease;
        set
        {
            Settings.EditOnRelease = value;
            OnPropertyChanged();
        }
    }

    public bool ResetOnRelease
    {
        get => Settings.ResetOnRelease;
        set
        {
            Settings.ResetOnRelease = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Settings → Builds, Discord (CoreV2 #467).</summary>
    public bool DiscordRichPresence
    {
        get => Settings.DiscordRichPresence;
        set
        {
            Settings.DiscordRichPresence = value;
            OnPropertyChanged();
        }
    }

    public string DiscordRichPresenceHint => _host.RichPresence.Available
        ? "Your Discord profile shows the build, whether you're in the lobby or in a match, and how many play on your servers. Never your account name or an address."
        : "Shows Core on your Discord profile while Discord runs on this PC. This launcher version doesn't have Core's Discord application yet, so nothing is shown until an update adds it.";

    public bool UseRelease
    {
        get => Settings.Dlls.Source == DllSource.Release;
        set
        {
            Settings.Dlls.Source = value ? DllSource.Release : DllSource.Local;
            OnPropertyChanged();
            OnPropertyChanged(nameof(UseLocal));
        }
    }

    public bool UseLocal
    {
        get => !UseRelease;
        set => UseRelease = !value;
    }

    public string LocalFolder
    {
        get => Settings.Dlls.LocalFolder;
        set
        {
            Settings.Dlls.LocalFolder = value.Trim();
            OnPropertyChanged();
        }
    }

    public bool BackendManaged
    {
        get => Settings.Backend.Source == BackendSource.Managed;
        set => SetBackendSource(value, BackendSource.Managed);
    }

    public bool BackendFromFolder
    {
        get => Settings.Backend.Source == BackendSource.Folder;
        set => SetBackendSource(value, BackendSource.Folder);
    }

    public bool BackendExternal
    {
        get => Settings.Backend.Source == BackendSource.External;
        set => SetBackendSource(value, BackendSource.External);
    }

    private void SetBackendSource(bool selected, BackendSource source)
    {
        if (!selected)
        {
            return;
        }

        Settings.Backend.Source = source;
        ShowAdvanced |= source == BackendSource.External; // its port is in there
        OnPropertyChanged(nameof(BackendManaged));
        OnPropertyChanged(nameof(BackendFromFolder));
        OnPropertyChanged(nameof(BackendExternal));
    }

    public string BackendFolder
    {
        get => Settings.Backend.Folder;
        set
        {
            Settings.Backend.Folder = value.Trim();
            OnPropertyChanged();
        }
    }

    public string BackendDataFolder
    {
        get => Settings.Backend.DataFolder;
        set
        {
            Settings.Backend.DataFolder = value.Trim();
            OnPropertyChanged();
        }
    }

    public Func<string, string?>? PickFolder { get; set; }

    [RelayCommand]
    private async Task AddBuildAsync()
    {
        if (PickFolder?.Invoke("Pick the build folder (the one with Engine and FortniteGame)") is not { } folder)
        {
            return;
        }

        Message = "Checking the build…";
        var detected = await Task.Run(() => BuildDetector.Detect(folder));
        Message = BuildMessages.Describe(detected, AllowUnsupportedBuilds).Text;
        if (detected is null)
        {
            return;
        }

        var build = KnownBuilds.Create(detected.Folder, detected.Version, AllowUnsupportedBuilds);
        var problem = await Task.Run(() => BuildCheck.Problem(build));
        var name = build.Name;
        for (var copy = 2; Settings.Builds.Any(existing => string.Equals(existing.Name, build.Name, StringComparison.OrdinalIgnoreCase)); ++copy)
        {
            build.Name = $"{name} ({copy})";
        }

        Settings.Builds.Add(build);
        var editor = new BuildEditor(build);
        Builds.Add(editor);
        SelectedBuild = editor;
        Message = KnownBuilds.SupportOf(build.Changelist) switch
        {
            BuildSupport.Full => $"Added {build.Name}",
            BuildSupport.InProgress => $"Added {build.Name}. {KnownBuilds.InProgressWarning(build.Changelist)}",
            _ => AllowUnsupportedBuilds ? $"Added {build.Name} with Core's defaults. {KnownBuilds.UnsupportedWarning(build.Name)}"
                : $"Added {build.Name}. Core doesn't support it yet: its DLLs stay off until you turn them on, or turn on {KnownBuilds.AllowUnsupportedSetting} to try it.",
        };
        if (problem is not null)
        {
            Message = $"{Message.TrimEnd('.')}. {problem}";
        }
    }

    [RelayCommand]
    private void RemoveBuild()
    {
        if (SelectedBuild is not { } build)
        {
            return;
        }

        Settings.Builds.Remove(build.Settings);
        Builds.Remove(build);
        SelectedBuild = Builds.FirstOrDefault();
    }

    [RelayCommand]
    private void BrowseLocalFolder()
    {
        if (PickFolder?.Invoke("Pick the folder with Core.dll, CoreClient.dll and CoreRedirect.dll") is { } folder)
        {
            LocalFolder = folder;
        }
    }

    [RelayCommand]
    private void BrowseBackendFolder()
    {
        if (PickFolder?.Invoke("Pick the Core-Backend folder") is { } folder)
        {
            BackendFolder = folder;
        }
    }

    [RelayCommand]
    private void BrowseBackendDataFolder()
    {
        if (PickFolder?.Invoke("Pick the backend's data folder") is { } folder)
        {
            BackendDataFolder = folder;
        }
    }

    /// <summary>
    /// Whether a value on the page differs from the saved one. The build picked in the list only says which one is being
    /// looked at, so on its own it isn't a change.
    /// </summary>
    public bool HasUnsavedChanges =>
        Builds.Any(build => build.Name.Trim() != build.Settings.Name) || !SettingsStore.Same(_opened, Settings);

    /// <summary>
    /// Asks what to do with unsaved changes, if there are any, before the page is left or the launcher closes. False when
    /// the player stays, or chose Save and the settings can't be saved: <see cref="Message"/> then says why.
    /// </summary>
    public bool CanLeave(Func<UnsavedChoice> ask) =>
        !HasUnsavedChanges || ask() switch
        {
            UnsavedChoice.Save => TrySave(),
            UnsavedChoice.Discard => true,
            _ => false,
        };

    [RelayCommand]
    private void Save() => TrySave();

    private bool TrySave()
    {
        if (Builds.GroupBy(build => build.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1 || group.Key.Length == 0))
        {
            Message = "Every build needs its own name";
            return false;
        }

        if (Settings.Dlls.Source == DllSource.Local && !Directory.Exists(Settings.Dlls.LocalFolder))
        {
            Message = "The local DLL folder doesn't exist";
            return false;
        }

        if (Settings.Backend.UseRemote && !BackendEndpoint.TryParse(Settings.Backend.Remote.Address, out _, out var remoteProblem))
        {
            Message = $"Friend's backend: {remoteProblem}";
            SelectedTab = 2;
            return false;
        }

        foreach (var build in Builds)
        {
            build.Settings.Name = build.Name.Trim();
        }

        if (SelectedBuild is not null)
        {
            Settings.SelectedBuild = SelectedBuild.Settings.Name;
        }

        // "Don't ask again" on a prompt that came up over this page was saved without it.
        if (Settings.AskToOpenFirewall == _opened.AskToOpenFirewall)
        {
            Settings.AskToOpenFirewall = _host.Settings.AskToOpenFirewall;
        }

        if (Settings.AskToTrustLocalHttps == _opened.AskToTrustLocalHttps)
        {
            Settings.AskToTrustLocalHttps = _host.Settings.AskToTrustLocalHttps;
        }

        try
        {
            _host.SaveSettings(Settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Message = $"Couldn't save the settings: {exception.Message}";
            return false;
        }

        _finished(true);
        return true;
    }

    [RelayCommand]
    private void Discard() => _finished(false);

    public string Version => $"v{_host.Updater.Current.ToString(3)}";

    public string DataFolder => _host.Paths.Root;

    [RelayCommand]
    private void OpenDataFolder() => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_host.Paths.Root) { UseShellExecute = true });

    [RelayCommand]
    private void OpenBuildFolder()
    {
        if (SelectedBuild is { } build && Directory.Exists(build.Settings.Path))
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(build.Settings.Path) { UseShellExecute = true });
        }
    }
}

/// <summary>Edits one build; the DLL lists are kept in load order (redirect first).</summary>
public sealed partial class BuildEditor : ObservableObject
{
    private static readonly DllRole[] LoadOrder = [DllRole.Redirect, DllRole.Client, DllRole.Server];

    public BuildEditor(BuildSettings settings)
    {
        Settings = settings;
        Name = settings.Name;
    }

    public BuildSettings Settings { get; }

    [ObservableProperty]
    public partial string Name { get; set; }

    public string Path
    {
        get => Settings.Path;
        set
        {
            Settings.Path = value.Trim();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ExecutableStatus));
        }
    }

    public string Executable
    {
        get => Settings.Executable;
        set
        {
            Settings.Executable = value.Trim();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ExecutableStatus));
        }
    }

    public string ExecutableStatus => PeImage.CheckX64(Settings.ExecutablePath, dll: false) is null ? "Fortnite is in it" : "No working Fortnite in this folder";

    /// <summary>How far Core supports the build, from the changelist it was added with.</summary>
    public string Support => KnownBuilds.SupportOf(Settings.Changelist) switch
    {
        BuildSupport.Full => $"{KnownBuilds.NameOf(Settings.Changelist)}: supported",
        BuildSupport.InProgress => $"{KnownBuilds.NameOf(Settings.Changelist)}: {KnownBuilds.InProgressNote}",
        _ => Settings.Changelist > 0 ? $"CL {Settings.Changelist}: not a build Core supports" : "Unknown version: not a build Core supports",
    };

    public string ClientArguments
    {
        get => Settings.ClientArguments;
        set => Settings.ClientArguments = value.Trim();
    }

    public string ServerArguments
    {
        get => Settings.ServerArguments;
        set => Settings.ServerArguments = value.Trim();
    }

    public bool UseHttpProxy
    {
        get => Settings.UseHttpProxy;
        set => Settings.UseHttpProxy = value;
    }

    /// <summary>Servers for this build on top of the selected build's (Core-Launcher #18).</summary>
    public int ExtraServers
    {
        get => Settings.ExtraServers;
        set => Settings.ExtraServers = Math.Clamp(value, 0, SettingsStore.MaxInstances);
    }

    public bool ClientRedirect
    {
        get => Settings.ClientDlls.Contains(DllRole.Redirect);
        set => Toggle(Settings.ClientDlls, DllRole.Redirect, value);
    }

    public bool ClientClient
    {
        get => Settings.ClientDlls.Contains(DllRole.Client);
        set => Toggle(Settings.ClientDlls, DllRole.Client, value);
    }

    public bool ServerRedirect
    {
        get => Settings.ServerDlls.Contains(DllRole.Redirect);
        set => Toggle(Settings.ServerDlls, DllRole.Redirect, value);
    }

    public bool ServerServer
    {
        get => Settings.ServerDlls.Contains(DllRole.Server);
        set => Toggle(Settings.ServerDlls, DllRole.Server, value);
    }

    /// <summary>Shows settings changed outside the editor (Allow unsupported builds).</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);

    private static void Toggle(List<DllRole> list, DllRole role, bool on)
    {
        var roles = list.Where(existing => existing != role).ToHashSet();
        if (on)
        {
            roles.Add(role);
        }

        list.Clear();
        list.AddRange(LoadOrder.Where(roles.Contains));
    }
}
