using System.Collections.Concurrent;
using System.Text.Json;
using Core.Launcher.Hosting.Native;

namespace Core.Launcher.Hosting.Components;

/// <summary>A file of the installed Core-Backend as it was when it was last known to be right.</summary>
/// <param name="Written">Its last write time (UTC ticks): with the size, how a later change to it shows.</param>
/// <param name="Sha">Git's hash of it; null for a dependency's file.</param>
internal sealed record BackendFile(string Path, long Size, long Written, string? Sha = null)
{
    /// <summary>The file on disk now, or null when it isn't there (or is a link to somewhere else).</summary>
    public static BackendFile? Read(string folder, string relative, string? sha = null)
    {
        // By its own path, not from listing the folder: a listing has old values for a file that was changed through
        // another of its hard links.
        var info = new FileInfo(Downloads.PathInside(folder, relative));
        return info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint) ? new BackendFile(relative, info.Length, info.LastWriteTimeUtc.Ticks, sha) : null;
    }
}

/// <summary>What the next update may take from the installed version without reading it (Backend\installed-files.json).</summary>
/// <param name="Folder">The version's folder in Backend\versions.</param>
/// <param name="Dependencies"><see cref="BackendFiles.DependenciesOf"/> when npm installed them.</param>
/// <param name="Files">Only files whose content was compared with git's hash; the others are read by the next update.</param>
internal sealed record InstalledBackendFiles(string Folder, string Dependencies, IReadOnlyList<BackendFile> Files, IReadOnlyList<BackendFile> Modules)
{
    /// <summary>The list for the version in <paramref name="folder"/>, or null when there is none (an older launcher installed it).</summary>
    public static InstalledBackendFiles? Read(string path, string folder)
    {
        try
        {
            var files = JsonSerializer.Deserialize<InstalledBackendFiles>(File.ReadAllText(path));
            return files is { Dependencies: not null, Files: not null, Modules: not null } && files.Folder == Path.GetFileName(folder) ? files : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Puts a new Core-Backend version together from the installed one. GitHub lists every file with its hash in one request;
/// a file the installed version has with that hash is hard-linked, the others are downloaded. A link takes no time and no
/// space, and neither the backend nor the launcher ever writes into a version's folder, so the two versions can share it.
/// </summary>
internal static class BackendFiles
{
    // More than this is a job for the archive, which is one compressed download.
    private const int MostChangedFiles = 400;
    private const long MostChangedBytes = 150L << 20;

    private const string Modules = "node_modules";

    // npm may write these two where they are, so they are never shared with the installed version.
    private static readonly string[] NpmFiles = ["package.json", "package-lock.json"];

    /// <summary>Fills <paramref name="staging"/>, or throws. Returns the files whose size and time the next update may trust.</summary>
    public static async Task<IReadOnlyList<BackendFile>> UpdateAsync(GitHubClient github, string repository, string reference, InstalledBackend from, InstalledBackendFiles? known, string staging, IProgress<string>? progress, Action<string> log, CancellationToken cancellation)
    {
        progress?.Report("Updating Core-Backend: looking for what changed");
        var files = await github.FilesAsync(repository, reference, cancellation);
        var trusted = (known?.Files ?? []).ToDictionary(file => file.Path, StringComparer.Ordinal);
        var kept = new ConcurrentBag<BackendFile>();
        var changed = new ConcurrentBag<RepositoryFile>();
        var parallel = OnEveryProcessor(cancellation);
        await Parallel.ForEachAsync(files, parallel, (file, _) =>
        {
            if (Unchanged(from.Folder, file, trusted.GetValueOrDefault(file.Path)) is { } same)
            {
                kept.Add(same);
            }
            else
            {
                changed.Add(file);
            }

            return ValueTask.CompletedTask;
        });

        var bytes = changed.Sum(file => file.Size);
        if (changed.Count > MostChangedFiles || bytes > MostChangedBytes)
        {
            throw new InvalidDataException($"{changed.Count} files changed ({bytes >> 20} MB)");
        }

        var count = changed.Count == 1 ? "1 changed file" : $"{changed.Count} changed files";
        progress?.Report($"Updating Core-Backend: {count}");
        log($"Updating Core-Backend {from.Id} to {reference}: {count} ({bytes / 1048576.0:0.0} MB), {kept.Count} taken from the installed version");
        CreateFolders(staging, files.Select(file => file.Path));

        var result = new ConcurrentBag<BackendFile>();
        await Parallel.ForEachAsync(changed, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellation }, async (file, token) =>
        {
            var content = await github.FileAsync(repository, reference, file, token);
            await using (var target = new FileStream(Downloads.PathInside(staging, file.Path), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await target.WriteAsync(content, token);
                target.Flush(flushToDisk: true); // The next update trusts its size and time.
            }

            if (BackendFile.Read(staging, file.Path, file.Sha) is { } written)
            {
                result.Add(written);
            }
        });

        await Parallel.ForEachAsync(kept, parallel, (file, _) =>
        {
            if (Take(from.Folder, staging, file.Path, link: !NpmFiles.Contains(file.Path)))
            {
                result.Add(file);
            }

            return ValueTask.CompletedTask;
        });
        return [.. result];
    }

    /// <summary>What npm installs the dependencies from: the same Node.js and package files give the same node_modules.</summary>
    public static string DependenciesOf(string folder, string? node) =>
        string.Join(' ', [node ?? "", .. NpmFiles.Select(name => Path.Combine(folder, name)).Select(path => File.Exists(path) ? Sha(path) : "none")]);

    /// <summary>Every file in the version's node_modules; empty when it isn't a plain folder of files, and then npm installs the next one's.</summary>
    public static IReadOnlyList<BackendFile> ModulesOf(string folder)
    {
        var entries = new DirectoryInfo(Path.Combine(folder, Modules)).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).ToList();
        return entries.Any(entry => entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            ? []
            : [.. entries.OfType<FileInfo>().Select(file => BackendFile.Read(folder, Path.GetRelativePath(folder, file.FullName))).OfType<BackendFile>()];
    }

    /// <summary>Takes node_modules from the installed version when every file is as npm left it. False leaves none in <paramref name="staging"/>.</summary>
    public static async Task<bool> TakeModulesAsync(InstalledBackendFiles known, string from, string staging, CancellationToken cancellation)
    {
        try
        {
            if (known.Modules.Count == 0 || known.Modules.Any(file => BackendFile.Read(from, file.Path) != file))
            {
                return false;
            }

            CreateFolders(staging, known.Modules.Select(file => file.Path));
            await Parallel.ForEachAsync(known.Modules, OnEveryProcessor(cancellation), (file, _) =>
            {
                Take(from, staging, file.Path, link: true);
                return ValueTask.CompletedTask;
            });
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException && !Explain.IsDiskFull(exception))
        {
            if (Directory.Exists(Path.Combine(staging, Modules)))
            {
                Directory.Delete(Path.Combine(staging, Modules), true);
            }

            return false;
        }
    }

    // The installed file when it is the listed one: by its size and time when they were noted for this hash, else by reading it.
    private static BackendFile? Unchanged(string folder, RepositoryFile file, BackendFile? trusted)
    {
        try
        {
            var installed = BackendFile.Read(folder, file.Path, file.Sha);
            return installed?.Size == file.Size && (installed == trusted || Sha(Downloads.PathInside(folder, file.Path)) == file.Sha) ? installed : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static ParallelOptions OnEveryProcessor(CancellationToken cancellation) =>
        new() { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount), CancellationToken = cancellation };

    private static string Sha(string path)
    {
        using var file = File.OpenRead(path);
        return GitHubClient.BlobSha(file);
    }

    private static void CreateFolders(string folder, IEnumerable<string> files)
    {
        foreach (var name in files.Select(file => Path.GetDirectoryName(Downloads.PathInside(folder, file))!).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(name);
        }
    }

    /// <summary>Links a file, or copies it where that isn't possible (FAT and exFAT have no hard links). Returns whether it is a link.</summary>
    private static bool Take(string from, string to, string relative, bool link)
    {
        var source = Downloads.PathInside(from, relative);
        var target = Downloads.PathInside(to, relative);
        if (link && Kernel32.CreateHardLink(target, source, 0))
        {
            return true;
        }

        File.Copy(source, target);
        return false;
    }
}
