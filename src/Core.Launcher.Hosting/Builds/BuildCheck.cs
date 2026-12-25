using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Builds;

/// <summary>
/// What is wrong with a copy of a build on this PC: its exe gone, a download that isn't complete, paks cut short, files
/// OneDrive keeps online only. The game only closes or hangs on them. A warning, never a reason not to start.
/// </summary>
public static class BuildCheck
{
    /// <summary>FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: a OneDrive (or other cloud) file whose content isn't on this PC.</summary>
    private const FileAttributes OnlineOnly = (FileAttributes)0x00400000;

    private const int NamesShown = 3;

    /// <summary>One or two sentences for the player, or null when nothing is wrong. Reads the disk: not for the window's thread.</summary>
    public static string? Problem(BuildSettings build)
    {
        try
        {
            if (!Directory.Exists(build.Path))
            {
                return null; // Home says that the folder can't be found.
            }

            if (!File.Exists(build.ExecutablePath))
            {
                return ExecutableMissing(build);
            }

            var folder = ServerAssets.PaksFolder(build.Path);
            var paks = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*.pak", SearchOption.AllDirectories)
                    .Where(path => !Path.GetFileName(path).StartsWith(ServerAssets.CorePakPrefix, StringComparison.OrdinalIgnoreCase)).ToList()
                : [];
            if (paks.Count == 0)
            {
                return $"This copy of {build.Name} isn't complete: there are no game files (.pak) in {folder}. Copy or unpack the whole build again.";
            }

            // Before any pak is opened: reading a byte of an online-only file makes OneDrive download all of it.
            var online = paks.Append(build.ExecutablePath).Count(IsOnlineOnly);
            if (online > 0)
            {
                return $"{online} of the files of {build.Name} {(online == 1 ? "is" : "are")} only in the cloud, not on this PC. Right-click the build's folder and choose Always keep on this device, or move the build out of OneDrive.";
            }

            // Every pak without a footer means a pak version this launcher doesn't read, not that all are damaged. Save
            // the World's pak has its own warning (KnownBuilds.LacksSaveTheWorld): every shared 14.30 is cut short there.
            var cut = paks.Where(KnownBuilds.IsCutShort).ToList();
            var names = cut.Select(path => Path.GetFileName(path)!)
                .Where(name => !(KnownBuilds.ChecksSaveTheWorld(build) && name.StartsWith("pakchunk11", StringComparison.OrdinalIgnoreCase)))
                .Order(StringComparer.OrdinalIgnoreCase).ToList();
            return cut.Count == paks.Count || names.Count == 0 ? null
                : $"This copy of {build.Name} is damaged: {string.Join(", ", names.Take(NamesShown))}{(names.Count > NamesShown ? $" and {names.Count - NamesShown} more" : "")} in {folder} {(names.Count == 1 ? "is" : "are")} cut short. Copy or download the build again.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The build's folder is there without its exe, the file antiviruses take most.</summary>
    public static string ExecutableMissing(BuildSettings build) =>
        $"{Path.GetFileName(build.ExecutablePath)} is missing from {build.Name}: an antivirus removed it, or the copy isn't complete. Allow {build.Path} in your antivirus, then put the file back or copy the build again.";

    private static bool IsOnlineOnly(string path) => File.GetAttributes(path).HasFlag(OnlineOnly);
}
