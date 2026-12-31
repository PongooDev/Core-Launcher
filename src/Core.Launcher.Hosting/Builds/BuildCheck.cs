using System.Collections.Concurrent;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Builds;

/// <summary>
/// What is wrong with a copy of a build on this PC: its exe gone, a download that isn't complete, paks cut short, files
/// OneDrive keeps online only, another project's DLL beside the exe (<see cref="ForeignDlls"/>). The game only closes or hangs on them. A warning, never a reason not to start.
/// </summary>
public static class BuildCheck
{
    /// <summary>FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: a OneDrive (or other cloud) file whose content isn't on this PC.</summary>
    private const FileAttributes OnlineOnly = (FileAttributes)0x00400000;

    private const int NamesShown = 3;

    private const string Again = "Extract the build again, or download it again if that doesn't help.";

    // What each folder's last check said, and what it looked like then.
    private static readonly ConcurrentDictionary<(string Path, int Changelist), (string Stamp, string? Problem)> Checked = new();

    /// <summary>
    /// One or two sentences for the player, or null when nothing is wrong. Reads the disk: not for the window's thread. A
    /// folder is looked at again only once its files have other names, sizes or times.
    /// </summary>
    public static string? Problem(BuildSettings build)
    {
        try
        {
            if (!File.Exists(build.ExecutablePath))
            {
                return Look(build);
            }

            var (key, stamp) = ((build.Path, build.Changelist), BuildFiles.Stamp(build.ExecutablePath, ServerAssets.PaksFolder(build.Path)));
            if (Checked.TryGetValue(key, out var before) && before.Stamp == stamp)
            {
                return before.Problem;
            }

            var problem = Look(build);
            Checked[key] = (stamp, problem);
            return problem;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? Look(BuildSettings build)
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
            return $"This copy of {build.Name} isn't complete: there are no game files (.pak) in {folder}. {Again}";
        }

        // Before any pak is opened: reading a byte of an online-only file makes OneDrive download all of it.
        var containers = KnownBuilds.UsesIoStore(build)
            ? Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
                .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".utoc" or ".ucas").ToList()
            : [];
        var online = paks.Concat(containers).Append(build.ExecutablePath).Count(IsOnlineOnly);
        if (online > 0)
        {
            return $"{online} of the files of {build.Name} {(online == 1 ? "is" : "are")} only in the cloud, not on this PC. Right-click the build's folder and choose Always keep on this device, or move the build out of OneDrive.";
        }

        if (BuildFiles.IsExecutableCut(build.ExecutablePath))
        {
            return $"This copy of {build.Name} is damaged: {Path.GetFileName(build.ExecutablePath)} is empty or cut short. {Again}";
        }

        // Save the World's files aren't judged on the builds where Core takes damaged ones away.
        var files = new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)
            .Where(file => !file.Name.StartsWith(ServerAssets.CorePakPrefix, StringComparison.OrdinalIgnoreCase)
                && !(KnownBuilds.ChecksSaveTheWorld(build) && file.Name.StartsWith("pakchunk11", StringComparison.OrdinalIgnoreCase))).ToList();
        var empty = files.Where(file => file.Length == 0 && file.Extension.ToLowerInvariant() is ".pak" or ".sig" or ".utoc" or ".ucas")
            .Select(file => file.Name).Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (empty.Count > 0)
        {
            return $"This copy of {build.Name} is damaged: {List(empty)} in {folder} {(empty.Count == 1 ? "is" : "are")} empty. {Again}";
        }

        // Every pak without a footer means a pak version this launcher doesn't read, not that all are damaged. Save
        // the World's pak isn't judged: no other mode needs it, and every shared 14.30 is cut short there.
        var cut = paks.Where(pak => KnownBuilds.IsCutShort(pak) || BuildFiles.IndexIsOutside(pak)).ToList();
        var names = cut.Select(path => Path.GetFileName(path)!)
            .Where(name => !(KnownBuilds.ChecksSaveTheWorld(build) && name.StartsWith("pakchunk11", StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (cut.Count < paks.Count && names.Count > 0)
        {
            return $"This copy of {build.Name} is damaged: {List(names)} in {folder} {(names.Count == 1 ? "is" : "are")} cut short. {Again}";
        }

        // The game's packages: each of the build's paks has its container beside it, and global holds what all share.
        // A pak with files of its own and nothing beside it may be the player's (a mod), so it isn't judged.
        var broken = !KnownBuilds.UsesIoStore(build) ? []
            : paks.Select(path => Path.ChangeExtension(path, null)).Append(Path.Combine(folder, "global"))
                .Where(path => !Path.GetFileName(path).StartsWith("pakchunk11", StringComparison.OrdinalIgnoreCase))
                .Where(path => !IsPlayersPak(path))
                .Select(path => IoStore.Problem(path + ".pak")).OfType<string>()
                .Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (broken.Count == 0 && KnownBuilds.UsesIoStore(build))
        {
            broken = [.. BuildFiles.MissingPartners(files).Concat(BuildFiles.MissingParts(files.Where(file => file.Extension.Equals(".utoc", StringComparison.OrdinalIgnoreCase)).Select(file => file.Name)))
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
        }

        if (broken.Count > 0)
        {
            return $"This copy of {build.Name} isn't complete: {List(broken)} in {folder} {(broken.Count == 1 ? "is" : "are")} missing or cut short. {Again}";
        }

        var blank = !KnownBuilds.UsesIoStore(build) ? []
            : files.Where(file => file.Extension.Equals(".ucas", StringComparison.OrdinalIgnoreCase) && BuildFiles.EndsBlank(file))
                .Select(file => file.Name).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return blank.Count == 0 ? ForeignDlls.Problem(build)
            : $"This copy of {build.Name} is damaged: {List(blank)} in {folder} {(blank.Count == 1 ? "was" : "were")} only extracted in part. {Again}";
    }

    // The build's paks hold next to nothing (365 bytes) wherever everything is in the container, except these.
    private static bool IsPlayersPak(string path) =>
        Path.GetFileName(path) is { } name && !name.Equals("global", StringComparison.OrdinalIgnoreCase)
        && !name.StartsWith("pakchunk0-", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("pakchunkEarly-", StringComparison.OrdinalIgnoreCase)
        && !File.Exists(path + ".utoc") && !File.Exists(path + ".ucas") && new FileInfo(path + ".pak").Length > 1024;

    private static string List(List<string> names) =>
        $"{string.Join(", ", names.Take(NamesShown))}{(names.Count > NamesShown ? $" and {names.Count - NamesShown} more" : "")}";

    /// <summary>The build's folder is there without its exe, the file antiviruses take most.</summary>
    public static string ExecutableMissing(BuildSettings build) =>
        $"{Path.GetFileName(build.ExecutablePath)} is missing from {build.Name}: an antivirus removed it, or the copy isn't complete. Allow {build.Path} in your antivirus, then put the file back or copy the build again.";

    internal static bool IsOnlineOnly(string path) => File.GetAttributes(path).HasFlag(OnlineOnly);
}
