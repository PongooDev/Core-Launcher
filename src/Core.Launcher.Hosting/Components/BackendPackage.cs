using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Core.Launcher.Hosting.Native;

namespace Core.Launcher.Hosting.Components;

/// <summary>A Core-Backend version to install: a release tag, or the default branch's head while the repository has no release.</summary>
/// <param name="Repository">With <paramref name="Reference"/> (a tag or commit), where its files are listed one by one; null when only the archive is known.</param>
public sealed record BackendVersion(string Id, string ArchiveUrl, string Description, string? Repository = null, string? Reference = null);

public sealed record InstalledBackend(string Id, string Folder);

/// <summary>
/// The Core-Backend the launcher installs and updates for players: the source of its latest release (or its default
/// branch while it has none), with its production dependencies installed by npm ci from package-lock.json. An update takes
/// what didn't change from the installed version (<see cref="BackendFiles"/>).
/// </summary>
public sealed class BackendPackage
{
    private const int KeptVersions = 2;
    private const string StagingSuffix = ".staging";

    private readonly LauncherPaths _paths;
    private readonly MarkerFile<Marker> _marker;
    private readonly GitHubClient _github;
    private readonly NodeRuntime _node;
    private readonly Action<string> _log;
    private readonly Func<string?> _inUse;
    private readonly Func<string?> _data;

    /// <param name="inUse">The folder the running backend was started from, if any: its version is never removed.</param>
    /// <param name="data">The backend's data folder as the settings have it: a version folder that holds it is never replaced or removed.</param>
    public BackendPackage(LauncherPaths paths, GitHubClient github, NodeRuntime node, Action<string> log, Func<string?>? inUse = null, Func<string?>? data = null)
    {
        _inUse = inUse ?? (() => null);
        _data = data ?? (() => null);
        _paths = paths;
        _github = github;
        _node = node;
        _log = log;
        _marker = new MarkerFile<Marker>(MarkerPath);
    }

    /// <summary>Replaces npm ci (tests): node.exe, the version's folder.</summary>
    internal Func<string, string, CancellationToken, Task>? DependencyInstaller { get; init; }

    /// <summary>The deleting of older versions, which nothing waits for: it takes seconds on a hard disk.</summary>
    internal Task Cleaning { get; private set; } = Task.CompletedTask;

    private string MarkerPath => Path.Combine(_paths.Backend, "installed.json");

    private string FilesPath => Path.Combine(_paths.Backend, "installed-files.json");

    /// <summary>The installed version, or null when there is none (or its folder is incomplete).</summary>
    public InstalledBackend? Installed
    {
        get
        {
            try
            {
                var marker = _marker.Read();
                if (marker is not { Id.Length: > 0, Folder.Length: > 0 })
                {
                    return null;
                }

                var folder = Path.Combine(_paths.BackendVersions, marker.Folder);
                return IsComplete(folder) ? new InstalledBackend(marker.Id, folder) : null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                return null;
            }
        }
    }

    public async Task<BackendVersion> LatestAsync(string repository, CancellationToken cancellation)
    {
        if (await _github.LatestReleaseAsync(repository, cancellation) is { } release)
        {
            return new BackendVersion(release.Tag, GitHubClient.SourceArchiveUrl(repository, release.Tag), $"release {release.Tag}", repository, release.Tag);
        }

        var (branch, commit) = await _github.DefaultBranchHeadAsync(repository, cancellation);
        var id = $"{branch}-{commit[..7]}";
        return new BackendVersion(id, GitHubClient.SourceArchiveUrl(repository, commit), $"{branch} at {commit[..7]} (no release yet)", repository, commit);
    }

    /// <summary>Installs the latest version unless it is the installed one. Returns the newly installed version, or null.</summary>
    /// <param name="repair">Install it again although it is the installed one: files of it are damaged.</param>
    public async Task<InstalledBackend?> UpdateAsync(string repository, IProgress<string>? progress, CancellationToken cancellation, bool repair = false)
    {
        progress?.Report($"Checking {repository}");
        var latest = await LatestAsync(repository, cancellation);
        if (Installed is { } installed && installed.Id == latest.Id && !repair)
        {
            progress?.Report($"Core-Backend {installed.Id} is up to date");
            return null;
        }

        return await InstallAsync(latest, progress, cancellation, repair);
    }

    /// <param name="repair">Take nothing from the installed version: its files are damaged.</param>
    public async Task<InstalledBackend> InstallAsync(BackendVersion version, IProgress<string>? progress, CancellationToken cancellation, bool repair = false)
    {
        var folder = Path.Combine(_paths.BackendVersions, SafeName(version.Id));
        if (Directory.Exists(folder) && HoldsData(folder))
        {
            throw new InvalidOperationException($"your backend data folder ({_data()}) is inside {folder}, which has to be replaced. Move it somewhere else and pick it in Settings → Backend");
        }

        var node = await _node.EnsureAsync(progress, cancellation);
        var staging = folder + StagingSuffix;
        var archive = folder + ".zip";
        DeleteFolder(staging);
        try
        {
            return await InstallAsync(version, node, folder, staging, archive, repair ? null : Installed, progress, cancellation);
        }
        finally
        {
            // What a failed install (npm, a full disk, cancelled) leaves behind.
            DeleteFolder(staging);
            DeleteFile(archive);
        }
    }

    private async Task<InstalledBackend> InstallAsync(BackendVersion version, string node, string folder, string staging, string archive, InstalledBackend? from, IProgress<string>? progress, CancellationToken cancellation)
    {
        var known = from is null ? null : InstalledBackendFiles.Read(FilesPath, from.Folder);
        var files = from is null ? null : await ChangedFilesAsync(version, from, known, staging, progress, cancellation);
        if (files is null)
        {
            _log($"Installing Core-Backend {version.Description} from {version.ArchiveUrl}");
            await Downloads.FileAsync(_github.Http, version.ArchiveUrl, archive, null, null,
                progress is null ? null : new Progress<string>(text => progress.Report($"Downloading Core-Backend {version.Id}: {text}")), cancellation);
            progress?.Report($"Unpacking Core-Backend {version.Id}");
            await Task.Run(() => Downloads.ExtractWithoutTopFolder(archive, staging), cancellation);
            DeleteFile(archive);
        }

        if (!File.Exists(Path.Combine(staging, "src", "main.js")) || !File.Exists(Path.Combine(staging, "package.json")))
        {
            throw new InvalidDataException($"Core-Backend {version.Id} has no src\\main.js or package.json");
        }

        var dependencies = BackendFiles.DependenciesOf(staging, _node.Version);
        if (!Directory.Exists(Path.Combine(staging, "node_modules"))
            && !(known?.Dependencies == dependencies && await BackendFiles.TakeModulesAsync(known, from!.Folder, staging, cancellation)))
        {
            progress?.Report("Installing Core-Backend's dependencies (npm ci)");
            await (DependencyInstaller ?? InstallDependenciesAsync)(node, staging, cancellation);
        }

        // The installed version stays until the marker names the new one, so a full disk or a kill up to there changes nothing.
        SetAside(folder);
        await Downloads.MoveFolderAsync(staging, folder, cancellation);

        // Before the marker: without the marker naming its folder, the list isn't used.
        await WriteAsync(FilesPath, new InstalledBackendFiles(Path.GetFileName(folder), dependencies, files ?? [], BackendFiles.ModulesOf(folder)), cancellation);
        var installed = new InstalledBackend(version.Id, folder);
        await WriteAsync(MarkerPath, new Marker(version.Id, Path.GetFileName(folder)), cancellation);
        _log($"Core-Backend {version.Id} installed");
        RemoveOldVersions(folder);
        return installed;
    }

    /// <summary>
    /// Puts the version together from the installed one and the files that changed. Null when it can't: then all of it is
    /// downloaded, which is always right.
    /// </summary>
    private async Task<IReadOnlyList<BackendFile>?> ChangedFilesAsync(BackendVersion version, InstalledBackend from, InstalledBackendFiles? known, string staging, IProgress<string>? progress, CancellationToken cancellation)
    {
        if (version is not { Repository: { } repository, Reference: { } reference })
        {
            return null;
        }

        try
        {
            return await BackendFiles.UpdateAsync(_github, repository, reference, from, known, staging, progress, _log, cancellation);
        }
        catch (Exception exception) when (!cancellation.IsCancellationRequested && !Explain.IsDiskFull(exception))
        {
            _log($"Can't update Core-Backend {from.Id} to {version.Id} by its changed files, so all of it is downloaded: {exception.Message}");
            DeleteFolder(staging);
            return null;
        }
    }

    private static async Task WriteAsync<T>(string path, T value, CancellationToken cancellation)
    {
        var temporary = path + ".tmp";
        await using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await file.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(value), cancellation);
            file.Flush(flushToDisk: true);
        }

        File.Move(temporary, path, true);
    }

    private async Task InstallDependenciesAsync(string node, string folder, CancellationToken cancellation)
    {
        var info = new ProcessStartInfo(node)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
        info.ArgumentList.Add(NodeRuntime.NpmScript(node));
        info.ArgumentList.Add(File.Exists(Path.Combine(folder, "package-lock.json")) ? "ci" : "install");
        info.ArgumentList.Add("--omit=dev");
        info.ArgumentList.Add("--no-audit");
        info.ArgumentList.Add("--no-fund");
        info.Environment["npm_config_update_notifier"] = "false";

        // In a job of its own: a package's install script isn't reached by killing npm's process tree (npm takes the cmd.exe
        // between them with it), and this way npm also ends when the launcher crashes.
        using var job = new JobObject();
        using var process = new Process { StartInfo = info };
        var output = new StringBuilder();
        process.OutputDataReceived += (_, line) => Append(output, line.Data);
        process.ErrorDataReceived += (_, line) => Append(output, line.Data);
        process.Start();
        job.Assign(process.SafeHandle);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellation);
        }
        catch (OperationCanceledException)
        {
            job.Dispose();
            process.WaitForExit(TimeSpan.FromSeconds(5));
            throw;
        }

        process.WaitForExit();
        foreach (var line in output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            _log($"npm: {line}");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"npm {info.ArgumentList[1]} failed with exit code {process.ExitCode} (see Launcher.log)");
        }
    }

    private static void Append(StringBuilder output, string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (output)
        {
            output.AppendLine(line);
        }
    }

    private static bool IsComplete(string folder) =>
        File.Exists(Path.Combine(folder, "src", "main.js")) && Directory.Exists(Path.Combine(folder, "node_modules"));

    // The previous version stays too, and the one the running backend uses, however many updates ago it was installed.
    private void RemoveOldVersions(string current)
    {
        var inUse = _inUse();
        var folders = new DirectoryInfo(_paths.BackendVersions).GetDirectories();
        foreach (var unfinished in folders.Where(IsStaging))
        {
            // One that was only set aside has a name of its own, which no install takes again.
            if (Guid.TryParseExact(Path.GetExtension(Path.GetFileNameWithoutExtension(unfinished.Name)).TrimStart('.'), "N", out _))
            {
                DeleteLater(unfinished.FullName);
            }
            else
            {
                DeleteFolder(unfinished.FullName);
            }
        }

        var old = folders
            .Where(folder => !IsStaging(folder)
                && !HoldsData(folder.FullName) && !IsPartOfData(folder.FullName)
                && !folder.FullName.Equals(current, StringComparison.OrdinalIgnoreCase)
                && !folder.FullName.Equals(inUse, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(folder => folder.CreationTimeUtc)
            .Skip(KeptVersions - 1);
        foreach (var folder in old)
        {
            try
            {
                SetAside(folder.FullName);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // In use: it stays, whole.
            }
        }
    }

    /// <summary>
    /// Whether the player picked a data folder (accounts, progress) inside this version's folder. The backend runs in its
    /// version's folder, so a relative one is in there too.
    /// </summary>
    private bool HoldsData(string folder) => _data() is { Length: > 0 } data && IsInside(Path.GetFullPath(data, folder), folder);

    /// <summary>Whether the folder is the data's own (the player picked Backend\versions itself as the data folder).</summary>
    private bool IsPartOfData(string folder) => _data() is { Length: > 0 } data && IsInside(folder, Path.GetFullPath(data, folder));

    private static bool IsInside(string path, string folder) =>
        (Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar)
            .StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Removes a version's folder, all of it or nothing: it is renamed first, which Windows refuses while a backend runs in
    /// it or a file of it is open (this then throws), and a delete cut short leaves an unfinished folder under a name
    /// that is never used, not half a version.
    /// </summary>
    private void SetAside(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        var aside = $"{folder}.{Guid.NewGuid():N}{StagingSuffix}";
        Directory.Move(folder, aside);
        DeleteLater(aside);
    }

    private void DeleteLater(string folder) => Cleaning = Cleaning.ContinueWith(_ => DeleteFolder(folder), TaskScheduler.Default);

    // An install the launcher was closed or killed in the middle of.
    private static bool IsStaging(DirectoryInfo folder) => folder.Name.EndsWith(StagingSuffix, StringComparison.OrdinalIgnoreCase);

    private static void DeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void DeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    // Folder is relative to Backend\versions, so the data folder can move.
    private sealed record Marker(string Id, string Folder);

    private static string SafeName(string id) => string.Concat(id.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
}
