using System.Diagnostics;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Native;
using Core.Launcher.Hosting.Paks;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Builds;

/// <summary>
/// Deletes a set of Save the World's files (pakchunk11) that closes the game: one whose .ucas has its full size and is
/// blank where the container's header is, as an unfinished download leaves it. The client mounts these sets before its
/// login screen, and ends itself ("I/O Error", 14.40 0x35B6A90) when a mounted container's header can't be read. The game
/// leaves out a set that is missing, cut short (0x34ACFF0 compares every block with the file's size) or without a sound
/// .pak or .utoc, so those stay. It can't be undone: anything in doubt stays too.
/// </summary>
public static class DamagedSaveTheWorld
{
    private const FileAttributes NotPlainlyHere = FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x00400000; // the last: BuildCheck.OnlineOnly

    private static readonly TimeSpan Settled = TimeSpan.FromHours(24);

    private static readonly string[] Sets = ["pakchunk11-WindowsClient", "pakchunk11_s1-WindowsClient"];

    // The .pak first: without it the game never opens the rest, should one of those not go.
    private static readonly string[] Extensions = [".pak", ".sig", ".utoc", ".ucas"];

    /// <summary>
    /// Before a client or a Save the World server starts. A line for the log about each set it deleted or couldn't delete;
    /// never throws, so the game starts either way. Reads the disk: not for the window's thread.
    /// </summary>
    public static IReadOnlyList<string> Delete(BuildSettings build)
    {
        // Only the builds whose code was read: 14.50's is 14.40's at other addresses (0x34BE160, 0x35CDC90).
        if (build.Changelist is not (KnownBuilds.Fortnite1440 or KnownBuilds.Fortnite1450))
        {
            return [];
        }

        var lines = new List<string>();
        foreach (var set in Sets)
        {
            try
            {
                if (Delete(build, set) is { } line)
                {
                    lines.Add(line);
                }
            }
            catch (Exception)
            {
                // Files in use, or that can't be read, aren't proven damaged.
            }
        }

        return lines;
    }

    private static string? Delete(BuildSettings build, string set)
    {
        var folder = Path.GetFullPath(ServerAssets.PaksFolder(build.Path));
        var files = Extensions.Select(extension => new FileInfo(Path.Combine(folder, set + extension))).Where(file => file.Exists).ToList();
        if (files.Count(file => file.Extension is ".pak" or ".utoc" or ".ucas") < 3 || files.Any(IsUnsettled) || IsLinked(new DirectoryInfo(folder)))
        {
            return null;
        }

        // Held until the end, and only opened when no other process reads or writes them.
        var open = new List<FileStream>();
        try
        {
            foreach (var file in files)
            {
                open.Add(new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Delete));
            }

            FileStream Opened(string extension) => open.Single(file => Path.GetExtension(file.Name) == extension);
            if (!IoStore.HasBlankHeader(Opened(".utoc"), Opened(".ucas")) || PakFile.Read(Opened(".pak")) is null || IsRunning(build))
            {
                return null;
            }

            var deleted = new List<string>();
            try
            {
                foreach (var file in files)
                {
                    file.Delete();
                    deleted.Add(file.Extension);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return $"Couldn't delete all of {set} in {folder} ({exception.Message}): its content is blank at the start, which closes the game. Deleted: {(deleted.Count == 0 ? "nothing" : string.Join(", ", deleted))}.";
            }

            return $"Deleted {set} ({string.Join(", ", deleted)}) from {folder}: its content is blank at the start, which closes the game. Save the World needs a complete copy of {build.Name}.";
        }
        finally
        {
            open.ForEach(file => file.Dispose());
        }
    }

    /// <summary>A link, only in the cloud, or changed in the last 24 hours: a paused download may still go on.</summary>
    private static bool IsUnsettled(FileInfo file) =>
        (file.Attributes & NotPlainlyHere) != 0
        || DateTime.UtcNow - (file.LastWriteTimeUtc > file.CreationTimeUtc ? file.LastWriteTimeUtc : file.CreationTimeUtc) < Settled;

    private static bool IsLinked(DirectoryInfo? folder)
    {
        for (; folder is not null; folder = folder.Parent)
        {
            if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a process of the build runs. One of Fortnite's that doesn't tell its path counts as the build's.</summary>
    private static bool IsRunning(BuildSettings build)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(build.Path)) + Path.DirectorySeparatorChar;
        bool IsInside(string path) => path.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        var running = false;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    // MainModule is null until a new process has loaded its first modules, 0.2 s on a busy PC. It is asked too
                    // because it has the path as it was started: the other one resolves a drive letter made with subst.
                    running |= (Kernel32.ImagePath(process.Id) is { } image && IsInside(image))
                        || (process.MainModule is { } module ? IsInside(module.FileName) : IsFortnite(process));
                }
                catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    running |= IsFortnite(process);
                }
            }
        }

        return running;
    }

    private static bool IsFortnite(Process process)
    {
        try
        {
            return process.ProcessName.StartsWith("Fortnite", StringComparison.OrdinalIgnoreCase);
        }
        catch (InvalidOperationException)
        {
            return false; // it has ended
        }
    }
}
