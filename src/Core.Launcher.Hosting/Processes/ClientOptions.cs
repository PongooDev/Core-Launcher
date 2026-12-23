using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Processes;

/// <summary>
/// The player's options CoreClient.dll reads from the game's command line (CoreV2 Core/Private/Configuration.cpp). Only a
/// client that loads it gets them, never a server; a CoreClient.dll from before an option ignores its switch.
/// </summary>
public static class ClientOptions
{
    public const string EditOnRelease = "-CoreEditOnRelease";
    public const string ResetOnRelease = "-CoreResetOnRelease";

    public static IReadOnlyList<string> Switches(LauncherSettings settings, BuildSettings build) =>
        build.ClientDlls.Contains(DllRole.Client)
            ? [.. settings.EditOnRelease ? [EditOnRelease] : Array.Empty<string>(), .. settings.ResetOnRelease ? [ResetOnRelease] : Array.Empty<string>()]
            : [];
}
