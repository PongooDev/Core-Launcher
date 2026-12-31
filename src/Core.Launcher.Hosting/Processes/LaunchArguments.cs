using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Processes;

public static class LaunchArguments
{
    /// <summary>Core-Backend default 4-letter password fallback for legacy and passwordless accounts.</summary>
    public const string Password = "Core";

    /// <summary>Authorized DedicatedServer OAuth client credentials.</summary>
    public const string DedicatedServerClientId = "ec684b8caddf4013849166972d1ca549";
    public const string DedicatedServerClientSecret = "e1f31c211f28413186262d37a13fc1d0";

    public static string Client(BuildSettings build, int backendPort, string playerName, string? password = null) => Client(build, BackendEndpoint.Local(backendPort), playerName, password);

    /// <summary>A client of the backend at <paramref name="backend"/>: this PC's, or a friend's.</summary>
    /// <param name="options">The player's switches for CoreClient.dll (<see cref="ClientOptions.Switches"/>).</param>
    public static string Client(BuildSettings build, BackendEndpoint backend, string playerName, string? password = null, IReadOnlyList<string>? options = null) =>
        CommandLine.Join([.. Portal(build.ClientArguments), build.ClientArguments, .. Common(build, build.ClientDlls, backend, playerName, password), .. options ?? []]);

    /// <summary>
    /// Switches every server needs, whatever its build's arguments say. -nullrhi: the engine's own null-RHI decision for
    /// servers is folded out of the client exe. -unattended: as Epic's dedicated servers run, FMessageDialog::Open logs
    /// the message and answers OK instead of opening a modal window that blocks startup (FApp::IsUnattended() reads it
    /// once, so it has to be on the original command line). -saveddirsuffix: the servers' own saved folder, whose
    /// Engine.ini turns XMPP off (<see cref="ServerConfig"/>). Clients never get them.
    /// </summary>
    public static IReadOnlyList<string> ServerSwitches { get; } = ["-nullrhi", "-unattended", $"-saveddirsuffix={ServerConfig.SavedDirSuffix}"];

    /// <param name="battleRoyale">A Battle Royale server (<see cref="KnownBuilds.BattleRoyaleServerArguments"/>).</param>
    /// <param name="region">The region it advertises (<see cref="ServerSettings.Region"/>); null keeps the build's arguments' own.</param>
    /// <param name="playlist">
    /// The playlist a Battle Royale server alone serves on its own map (<see cref="KnownBuilds.PlaylistServersOf"/>): CoreV2
    /// starts it on -CoreMap's URL and registers it for that playlist only (CoreV2 #809, #1109). The Battle Royale island's keeps the build's map and has a switch instead.
    /// </param>
    public static string Server(BuildSettings build, int backendPort, string login, bool battleRoyale = false, string? region = null, PlaylistServer? playlist = null) =>
        Server(build, BackendEndpoint.Local(backendPort), login, battleRoyale, region, playlist);

    /// <summary>A server for the backend at <paramref name="backend"/>: this PC's, or a friend's that trusts this PC's IP.</summary>
    public static string Server(BuildSettings build, BackendEndpoint backend, string login, bool battleRoyale = false, string? region = null, PlaylistServer? playlist = null) =>
        CommandLine.Join([.. Portal(build.ServerArguments), KnownBuilds.WithServerRegion(build.ServerArguments, region), .. Common(build, build.ServerDlls, backend, login),
            .. ServerSwitches.Where(name => !HasSwitch(build.ServerArguments, name)), .. battleRoyale ? [KnownBuilds.BattleRoyaleServerArguments] : Array.Empty<string>(),
            .. battleRoyale && playlist?.MapUrl is { } map ? [CommandLine.Switch("CoreMap", map)] : Array.Empty<string>(),
            .. battleRoyale && playlist?.ServerSwitch is { } name ? [name] : Array.Empty<string>()]);

    /// <summary>
    /// -epicportal, for a build whose edited arguments have lost it: without it or -noepicportal the game opens the Epic
    /// Games Launcher (com.epicgames.launcher://) instead of starting (14.40 0x52B2150). It goes before the edited arguments:
    /// a quote left open in them takes in everything after it. The game's other ways to the Epic Games Launcher read no
    /// switch; CoreRedirect.dll closes those (CoreV2 Redirect/EpicGamesLauncher.cpp).
    /// </summary>
    private static string[] Portal(string arguments) =>
        HasSwitch(arguments, "-epicportal") || HasSwitch(arguments, "-noepicportal") ? [] : ["-epicportal"];

    /// <summary>Whether the arguments have the switch as the engine reads them: a word of its own, not part of a quoted value.</summary>
    private static bool HasSwitch(string arguments, string name)
    {
        var quoted = false;
        var start = 0;
        for (var index = 0; index <= arguments.Length; ++index)
        {
            if (index < arguments.Length && arguments[index] == '"')
            {
                quoted = !quoted;
            }
            else if (index == arguments.Length || (!quoted && char.IsWhiteSpace(arguments[index])))
            {
                if (arguments.AsSpan(start, index - start).Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                start = index + 1;
            }
        }

        return false;
    }

    private static IEnumerable<string> Common(BuildSettings build, IReadOnlyList<DllRole> dlls, BackendEndpoint backend, string login, string? password = null)
    {
        // -httpproxy takes a plain HTTP proxy, which an https:// backend's reverse proxy isn't: CoreRedirect reaches that one.
        if (build.UseHttpProxy && !backend.Secure)
        {
            yield return $"-httpproxy={backend.Authority}";
        }

        // CoreRedirect sends Epic's hosts here (CoreV2 Core/Private/Configuration.cpp, default http://127.0.0.1:5595):
        // it puts this in front of each request's path, so any host and port work, and https:// as well as http://.
        if (dlls.Contains(DllRole.Redirect))
        {
            yield return $"-CoreBackend={backend.Url}";
        }

        yield return CommandLine.Switch("AUTH_LOGIN", login);
        yield return CommandLine.Switch("AUTH_PASSWORD", string.IsNullOrWhiteSpace(password) ? Password : password);
        yield return "-AUTH_TYPE=epic";
    }
}
