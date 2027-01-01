using System.Text.Json.Serialization;
using Core.Launcher.Hosting.Dlls;

namespace Core.Launcher.Hosting.Settings;

public sealed class LauncherSettings
{
    /// <summary>The settings format; older files are migrated on load (<see cref="SettingsStore.CurrentVersion"/>).</summary>
    public int Version { get; set; }

    /// <summary>False until the first-run setup has finished.</summary>
    public bool SetupComplete { get; set; }

    /// <summary>The launcher window's size when it last closed; 0 (or under the minimum) keeps the default.</summary>
    public double WindowWidth { get; set; }

    public double WindowHeight { get; set; }

    /// <summary>Whether the window was maximized when it last closed; its restored size is in the width and height.</summary>
    public bool WindowMaximized { get; set; }

    /// <summary>Whether the Logs page wraps long lines, kept for the next launch.</summary>
    public bool WrapLogLines { get; set; }

    public string PlayerName { get; set; } = "";

    public string Password { get; set; } = "";

    public string SelectedBuild { get; set; } = "";

    public List<BuildSettings> Builds { get; set; } = [];

    /// <summary>
    /// Lets builds Core doesn't support use it anyway: they get Core's defaults (<see cref="Core.Launcher.Hosting.Builds.KnownBuilds.SetAllowUnsupported"/>)
    /// and play and host with a warning instead of being turned away. Off by default; Core is only tested on the
    /// supported builds. Known builds whose support is in progress don't need it.
    /// </summary>
    public bool AllowUnsupportedBuilds { get; set; }

    /// <summary>
    /// While a client starts, shows the splash image the build ships for EasyAntiCheat (from 3.2: EasyAntiCheat\Launcher\SplashScreen.png)
    /// in a window with a progress bar, as real Fortnite did (<see cref="Processes.EacSplash"/>, Core-Launcher #12). Core doesn't run
    /// EasyAntiCheat. Off by default; builds without the image show nothing.
    /// </summary>
    public bool ShowEacSplash { get; set; }

    /// <summary>
    /// While editing a building piece, letting go of the select button confirms the edit, whatever the
    /// game's own Confirm Edit on Release says (<see cref="Processes.ClientOptions"/>). CoreClient.dll does it. Off by default.
    /// </summary>
    public bool EditOnRelease { get; set; }

    /// <summary>The same for the reset button: pressing it resets the piece, letting go confirms. Off by default.</summary>
    public bool ResetOnRelease { get; set; }

    /// <summary>
    /// Decrypts Arxan-packed builds (1.9.1 and up) before launch so Core can hook them, backing the exe up to
    /// <c>&lt;exe&gt;.ORIGINAL.bak</c> first (<see cref="Core.Launcher.Hosting.Builds.BuildDecryptor"/>). Off by default:
    /// it is new and only proven on some builds. A build is decrypted once and later launches use it as it is, so the
    /// setting stays on; turning it off puts each build's packed original back on its next launch.
    /// </summary>
    public bool DecryptPackedBuilds { get; set; }

    /// <summary>
    /// Shows Core on the player's Discord profile while Discord runs on this PC (<see cref="Discord.RichPresence"/>, CoreV2
    /// #467): who they're logged in as, and whether they're in the launcher, in the lobby or in a match, with the time
    /// since the game started. On by default; nothing is shown until the launcher has Core's Discord application id
    /// (<see cref="Discord.DiscordPresence.ApplicationId"/>).
    /// </summary>
    public bool DiscordRichPresence { get; set; } = true;

    /// <summary>
    /// Asks once at launch, after this PC's backend is ready, whether Windows should trust its https root: 7.00 and later
    /// open the V-Bucks purchase page at https://127.0.0.1, which only loads once Windows trusts the backend's own root
    /// (Core-Backend #377, Core-Launcher #22). On by default; the prompt's "Don't ask again", and the same setting in
    /// Settings → Backend → Local https, turn it off. Never asked on a friend's backend.
    /// </summary>
    public bool AskToTrustLocalHttps { get; set; } = true;

    /// <summary>
    /// Offers to open Windows Firewall for hosting when other PCs connect (Core-Backend #538): this PC's backend with
    /// remote access on, or servers hosting for a friend's backend, and the rules aren't there yet
    /// (<see cref="Servers.HostingFirewall"/>). Each time it says which ports and why, and only opens them, in one Windows
    /// administrator prompt, if the player agrees. On by default; the prompt's "Don't ask again", and the same setting in
    /// Settings → Servers → Windows Firewall, turn it off.
    /// </summary>
    public bool AskToOpenFirewall { get; set; } = true;

    public DllSettings Dlls { get; set; } = new();

    public BackendSettings Backend { get; set; } = new();

    public ServerSettings Servers { get; set; } = new();

    public BuildSettings? FindSelectedBuild() =>
        Builds.FirstOrDefault(build => string.Equals(build.Name, SelectedBuild, StringComparison.OrdinalIgnoreCase)) ?? Builds.FirstOrDefault();
}

public sealed class BuildSettings
{
    public string Name { get; set; } = "";

    /// <summary>The build's root folder, the one holding Engine and FortniteGame.</summary>
    public string Path { get; set; } = "";

    /// <summary>From Engine\Build\Build.version when the build was added; 0 when unknown.</summary>
    public int Changelist { get; set; }

    public string Executable { get; set; } = @"FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe";

    public string ClientArguments { get; set; } = "";

    public string ServerArguments { get; set; } = "";

    /// <summary>Adds <c>-httpproxy=127.0.0.1:&lt;backend port&gt;</c>, which sends the engine's HTTP through Core-Backend without a redirect DLL.</summary>
    public bool UseHttpProxy { get; set; }

    public List<DllRole> ClientDlls { get; set; } = [];

    public List<DllRole> ServerDlls { get; set; } = [];

    /// <summary>
    /// True when <see cref="LauncherSettings.AllowUnsupportedBuilds"/> gave this unsupported build Core's defaults;
    /// turning it off takes them back off unless they've been changed since.
    /// </summary>
    public bool CoreDefaultsAdded { get; set; }

    /// <summary>
    /// Servers kept running for this build on top of the selected build's (Core-Launcher #18), whichever build is
    /// selected, so players of another build have servers too: Battle Royale on a build that has it, otherwise Save the
    /// World (<see cref="Servers.ServerPlan"/>). 0, the default, hosts it only while it is the selected build.
    /// </summary>
    public int ExtraServers { get; set; }

    public string ExecutablePath => System.IO.Path.Combine(Path, Executable);
}

public enum DllSource
{
    Release,
    Local,
}

public sealed class DllSettings
{
    public DllSource Source { get; set; } = DllSource.Release;

    /// <summary>GitHub repository whose latest release holds the DLLs, as owner/name.</summary>
    public string Repository { get; set; } = "PongooDev/CoreV2";

    /// <summary>Folder holding locally built DLLs, e.g. CoreV2's x64\Release.</summary>
    public string LocalFolder { get; set; } = "";
}

public enum BackendSource
{
    /// <summary>The launcher installs Core-Backend and a Node.js runtime itself and keeps them updated.</summary>
    Managed,

    /// <summary>A Core-Backend checkout, run with the configured Node.js.</summary>
    Folder,

    /// <summary>A Core-Backend that is already running on the port.</summary>
    External,
}

public sealed class BackendSettings
{
    public BackendSource Source { get; set; } = BackendSource.Managed;

    /// <summary>GitHub repository the managed backend is installed from, as owner/name.</summary>
    public string Repository { get; set; } = "PongooDev/Core-Backend";

    /// <summary>The Core-Backend checkout for <see cref="BackendSource.Folder"/>, holding src\main.js and node_modules.</summary>
    public string Folder { get; set; } = "";

    /// <summary>Node.js for <see cref="BackendSource.Folder"/>; the managed backend uses the launcher's own.</summary>
    public string Node { get; set; } = "node";

    /// <summary>0 lets the backend pick a free port; the launcher reads it from the backend's log.</summary>
    public int Port { get; set; } = 5595;

    /// <summary>Empty uses the launcher's Backend\data for the managed backend, or &lt;Folder&gt;\data (the folder npm start uses).</summary>
    public string DataFolder { get; set; } = "";

    /// <summary>
    /// Play on a friend's backend (<see cref="Remote"/>) instead of this PC's: no backend runs here and clients are sent to
    /// theirs. Servers hosted here then host for theirs too, once their backend trusts this PC's IP (Core-Launcher #6).
    /// <see cref="Source"/> stays what "my own backend" means.
    /// </summary>
    public bool UseRemote { get; set; }

    /// <summary>The friend's backend in use when <see cref="UseRemote"/> is on.</summary>
    public RemoteBackend Remote { get; set; } = new();

    /// <summary>Friends' backends the player has saved, to switch between on Home.</summary>
    public List<RemoteBackend> SavedRemotes { get; set; } = [];

    /// <summary>
    /// Plays on a friend's backend from now on (first-run setup's "Connect to a friend's backend", Core-Launcher #11):
    /// turns <see cref="UseRemote"/> on and keeps the friend in <see cref="SavedRemotes"/>, updating the entry with the
    /// same address rather than adding another.
    /// </summary>
    public void UseFriend(string name, string address)
    {
        var friend = new RemoteBackend { Name = name.Trim(), Address = address.Trim() };
        UseRemote = true;
        Remote = friend.Copy();
        var saved = SavedRemotes.FirstOrDefault(remote => string.Equals(remote.Address.Trim(), friend.Address, StringComparison.OrdinalIgnoreCase));
        if (saved is null)
        {
            SavedRemotes.Add(friend);
        }
        else if (friend.Name.Length > 0)
        {
            saved.Name = friend.Name;
        }
    }
}

/// <summary>A friend's Core-Backend: a name for it and its address, host or IP with an optional :port (5595 when left out).</summary>
public sealed class RemoteBackend
{
    public string Name { get; set; } = "";

    public string Address { get; set; } = "";

    /// <summary>The name, or the address when it has none.</summary>
    [JsonIgnore]
    public string DisplayName => Name.Length > 0 ? Name : Address;

    public RemoteBackend Copy() => new() { Name = Name, Address = Address };
}

public sealed class ServerSettings
{
    public bool Enabled { get; set; } = true;

    public int Instances { get; set; } = 1;

    /// <summary>
    /// On a build with Battle Royale, how many servers host it, on top of <see cref="Instances"/> (which host Save the
    /// World). Each Battle Royale match takes a server of its own.
    /// </summary>
    public int BattleRoyaleInstances { get; set; } = 1;

    /// <summary>
    /// On 10.40 and later, one more Battle Royale server, started on The Combine's own map, that hosts only The Combine
    /// (<see cref="Builds.KnownBuilds.TheCombine"/>): the other servers never take its matches, so without it its queue
    /// waits. Off by default, as it is one more game process.
    /// </summary>
    public bool HostTheCombine { get; set; }

    /// <summary>
    /// On 12.00 and later, one more Battle Royale server, started on Creative's own map without the Battle Royale island,
    /// that hosts only Creative (<see cref="Builds.KnownBuilds.Creative"/>). Creative parties go to it first; while it is
    /// busy or off, the Battle Royale servers take them, where the hub loads on top of the island. On by default since
    /// v1.8.4, once it was confirmed working (CoreV2 #1109, #1123); settings saved before that are turned on once
    /// (<see cref="SettingsStore.CurrentVersion"/> 4).
    /// </summary>
    public bool HostCreative { get; set; } = true;

    /// <summary>
    /// On 12.50 and later, one more Battle Royale server, started on Party Royale's own island (Apollo_Papaya), that hosts
    /// only Party Royale (<see cref="Builds.KnownBuilds.PartyRoyale"/>): the other servers never take its matches, so without
    /// it its queue waits. Off by default, as it is one more game process.
    /// </summary>
    public bool HostPartyRoyale { get; set; }

    /// <summary>
    /// On 13.00 and later, one more Battle Royale server that hosts only Creative, with the whole Battle Royale map as the
    /// island (<see cref="Builds.KnownBuilds.BattleRoyaleIsland"/>). Off by default: it is one more game process, and players
    /// have that island only with Unreleased Creative Islands on in the admin panel.
    /// </summary>
    public bool HostBattleRoyaleIsland { get; set; }

    /// <summary>
    /// On 16.00 and 16.10, one more Battle Royale server, started on the Zero Crisis Finale's own map, that hosts only that mission
    /// (<see cref="Builds.KnownBuilds.ZeroCrisisFinale"/>). On by default since v2.0.17, and turned on once for settings saved
    /// before that (<see cref="SettingsStore.CurrentVersion"/> 6): without it players go straight to the lobby.
    /// </summary>
    public bool HostZeroCrisisFinale { get; set; } = true;

    /// <summary>
    /// Before a build's servers start, install its server assets pak (server-only content the PC paks lack) from
    /// Core-ServerAssets into its Paks folder, verified by SHA-256 (<see cref="Components.ServerAssets"/>). Off removes Core's pak.
    /// </summary>
    public bool DownloadServerAssets { get; set; } = true;

    /// <summary>
    /// Moves an idle server (ready, nobody in it) to a build whose players wait for a server none of the running ones can
    /// take, as the backend's GET /core/api/demand says (<see cref="Servers.ServerSwitcher"/>, Core-Launcher #18). The
    /// build has to be one of the launcher's builds. Off by default.
    /// </summary>
    public bool SwitchIdleServers { get; set; }

    /// <summary>A server that hasn't logged "Server ready" by then is restarted; 0 waits forever. The default waits longer for one that still moves (ServerPool.SlowReadyTimeout).</summary>
    public int ReadyTimeoutSeconds { get; set; } = 180;

    public const string DefaultLogin = "CoreServer{n}";

    /// <summary>Server login; {n} is the instance number, so each server has its own account.</summary>
    public string Login { get; set; } = DefaultLogin;

    /// <summary>
    /// This PC's name in its servers' logins on a friend's backend (<see cref="RemoteLoginFor"/>); empty uses the
    /// computer's name. Letters and digits only, up to <see cref="MaxPcNameLength"/>; anything else is dropped.
    /// </summary>
    public string RemoteName { get; set; } = "";

    public const int MaxPcNameLength = 10;

    /// <summary>
    /// Server <paramref name="instance"/>'s login: <see cref="Login"/> with {n} as its number, or with the number after it
    /// when it has no {n} (as Core.Server.Cli does), so no two servers share an account. Servers sharing one log each
    /// other out as each logs in, and a server logged out shuts down (CoreV2 #280).
    /// </summary>
    public string LoginFor(int instance) => Login.Contains("{n}", StringComparison.Ordinal)
        ? Login.Replace("{n}", instance.ToString(), StringComparison.Ordinal)
        : $"{Login}{instance}";

    /// <summary>
    /// Server <paramref name="instance"/>'s login on a friend's backend. The friend's own servers are CoreServer{n}, so
    /// with the default <see cref="Login"/> this PC's are CoreServer-&lt;PC&gt;-{n} (which Core-Backend also takes as a
    /// server account): servers on both PCs would share accounts otherwise. A login changed from the default is used
    /// as it is.
    /// </summary>
    public string RemoteLoginFor(int instance, string machineName) =>
        string.Equals(Login, DefaultLogin, StringComparison.OrdinalIgnoreCase)
            ? $"CoreServer-{PcName(RemoteName.Length > 0 ? RemoteName : machineName)}-{instance}"
            : LoginFor(instance);

    /// <summary>The ASCII letters and digits of <paramref name="name"/>, at most <see cref="MaxPcNameLength"/>; "PC" when none are left.</summary>
    public static string PcName(string? name)
    {
        var kept = new string([.. (name ?? "").Where(char.IsAsciiLetterOrDigit).Take(MaxPcNameLength)]);
        return kept.Length > 0 ? kept : "PC";
    }

    /// <summary>Whether server <paramref name="instance"/> (from 1) hosts Battle Royale on a build that has it: the ones after <see cref="Instances"/>.</summary>
    public bool HostsBattleRoyale(int instance) => instance > Instances;
}
