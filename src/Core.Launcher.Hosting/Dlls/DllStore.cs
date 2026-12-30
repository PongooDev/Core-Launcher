using System.Security.Cryptography;
using System.Text.Json;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Dlls;

public sealed class DllException(string message) : Exception(message);

/// <summary>Turns a DLL role into the file to load: from the CoreV2 release (downloaded once per tag) or a copy of a local build.</summary>
public sealed class DllStore
{
    private const string MarkerName = "release.json";

    private readonly LauncherPaths _paths;
    private readonly GitHubClient _github;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private DllSettings _settings = new();
    private string? _releaseFolder;

    public DllStore(LauncherPaths paths, GitHubClient github, Action<string> log)
    {
        _paths = paths;
        _github = github;
        _log = log;
    }

    public string? ReleaseTag { get; private set; }

    /// <summary>Why the last check for a release failed (no internet, a full drive), for the player; null when it worked.</summary>
    public string? Problem { get; private set; }

    public void Configure(DllSettings settings)
    {
        lock (_gate)
        {
            _settings = settings;
        }
    }

    public string Describe()
    {
        lock (_gate)
        {
            return _settings.Source == DllSource.Local
                ? $"Local: {(_settings.LocalFolder.Length > 0 ? _settings.LocalFolder : "no folder set")}"
                : $"Release: {ReleaseTag ?? "none downloaded"} ({_settings.Repository})";
        }
    }

    /// <summary>Downloads the latest release's DLLs if they aren't here yet. Offline or without a release, the newest downloaded one stays in use.</summary>
    public async Task RefreshAsync(IProgress<string>? progress, CancellationToken cancellation)
    {
        DllSettings settings;
        lock (_gate)
        {
            settings = _settings;
        }

        if (settings.Source != DllSource.Release)
        {
            return;
        }

        try
        {
            Problem = null;
            progress?.Report($"Checking {settings.Repository}");
            var release = await _github.LatestReleaseAsync(settings.Repository, cancellation);
            if (release is null)
            {
                _log($"{settings.Repository} has no release yet");
                progress?.Report($"{settings.Repository} has no release yet");
            }
            else
            {
                await DownloadAsync(release, progress, cancellation);
                progress?.Report($"Core DLLs {release.Tag}");
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException or TaskCanceledException or JsonException)
        {
            Problem = Explain.Why(exception);
            _log($"Couldn't check {settings.Repository} for a release: {exception.Message}");
            progress?.Report($"Couldn't check {settings.Repository}: {Problem}");
        }

        if (ReleaseTag is null && NewestDownloaded() is { } cached)
        {
            UseRelease(cached.Folder, cached.Tag);
            _log($"Using the downloaded release {cached.Tag}");
        }
    }

    private async Task DownloadAsync(Release release, IProgress<string>? progress, CancellationToken cancellation)
    {
        var folder = Path.Combine(_paths.ReleaseDlls, SafeName(release.Tag));
        var marker = ReadMarker(folder);
        if (marker is not null && Gone(folder, marker).Count == 0)
        {
            UseRelease(folder, release.Tag);
            return;
        }

        var assets = release.Assets.Where(asset => CoreDlls.All.Any(role => CoreDlls.FileName(role).Equals(asset.Name, StringComparison.OrdinalIgnoreCase))).ToList();
        if (assets.Count == 0)
        {
            _log($"Release {release.Tag} has none of {string.Join(", ", CoreDlls.All.Select(CoreDlls.FileName))}");
            return;
        }

        // Once downloaded (the marker is there, readable or not), a DLL is only fetched when it is gone or empty: one that is
        // there may be loaded by a running server, or be a build the host put in its place.
        var downloaded = File.Exists(Path.Combine(folder, MarkerName));
        var gone = downloaded ? assets.Where(asset => IsGone(Path.Combine(folder, asset.Name))).Select(asset => asset.Name).ToList() : null;
        if (gone is { Count: > 0 })
        {
            _log($"{string.Join(", ", gone)} of release {release.Tag} is gone from {folder} or empty, probably an antivirus or a crash of Windows; downloading it again");
        }

        Directory.CreateDirectory(folder);
        // All of them even when one fails, so that none still writes into the folder after this returned.
        await Task.WhenAll(assets.Where(asset => gone is null || gone.Contains(asset.Name)).Select(async asset =>
        {
            _log($"Downloading {asset.Name} ({asset.Size:N0} bytes) from release {release.Tag}");
            // GitHub's download host sometimes answers a 5xx or times out (Core-Launcher #19): try again a couple of times
            // before falling back to the newest downloaded release.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await _github.DownloadAssetAsync(asset, Path.Combine(folder, asset.Name),
                        progress is null ? null : new Progress<string>(text => progress.Report($"Downloading {asset.Name}: {text}")), cancellation);
                    break;
                }
                catch (Exception exception) when (attempt < DownloadAttempts && !cancellation.IsCancellationRequested && IsTransient(exception))
                {
                    _log($"Downloading {asset.Name} failed ({exception.Message}), trying again ({attempt + 1} of {DownloadAttempts})");
                    await Task.Delay(TimeSpan.FromSeconds(2 * attempt), cancellation);
                }
            }
        }));

        await File.WriteAllTextAsync(Path.Combine(folder, MarkerName),
            JsonSerializer.Serialize(new ReleaseMarker(release.Tag, release.PublishedAt, assets.Select(asset => asset.Name).ToList())), cancellation);
        UseRelease(folder, release.Tag);
        _log($"Release {release.Tag} ready");
    }

    private const int DownloadAttempts = 3;

    // A server error, a rate limit or a timeout: worth another try. A 404 or a bad file isn't.
    private static bool IsTransient(Exception exception) => exception switch
    {
        HttpRequestException { StatusCode: null } => true,
        HttpRequestException { StatusCode: { } status } => (int)status >= 500 || (int)status == 429,
        TaskCanceledException or IOException => true,
        _ => false
    };

    private void UseRelease(string folder, string tag)
    {
        lock (_gate)
        {
            _releaseFolder = folder;
            ReleaseTag = tag;
        }
    }

    private (string Folder, string Tag)? NewestDownloaded()
    {
        if (!Directory.Exists(_paths.ReleaseDlls))
        {
            return null;
        }

        return Directory.EnumerateDirectories(_paths.ReleaseDlls)
            .Select(folder => (Folder: folder, Marker: ReadMarker(folder)))
            .Where(entry => entry.Marker is not null)
            .OrderBy(entry => Gone(entry.Folder, entry.Marker!).Count > 0)
            .ThenByDescending(entry => entry.Marker!.PublishedAt)
            .Select(entry => ((string Folder, string Tag)?)(entry.Folder, entry.Marker!.Tag))
            .FirstOrDefault();
    }

    /// <summary>
    /// Whether the DLL isn't there, or has no content: a bluescreen or power cut soon after its download leaves it empty or
    /// full of zeroes, and it stayed so until the next release.
    /// </summary>
    private static bool IsGone(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return file.ReadByte() is -1 or 0;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The DLLs that were downloaded into <paramref name="folder"/> and aren't there any more (<see cref="IsGone"/>).</summary>
    private static List<string> Gone(string folder, ReleaseMarker marker) =>
        [.. (marker.Assets ?? []).Where(name => IsGone(Path.Combine(folder, name)))];

    private static ReleaseMarker? ReadMarker(string folder)
    {
        try
        {
            return JsonSerializer.Deserialize<ReleaseMarker>(File.ReadAllText(Path.Combine(folder, MarkerName)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Whether a release was downloaded, so games can start without asking GitHub.</summary>
    public bool HasDownloaded => NewestDownloaded() is not null;

    /// <summary><see cref="Resolve(DllRole)"/> for each of a game's DLLs, all of one release although an update may arrive meanwhile.</summary>
    public List<(DllRole Role, string Path)> Resolve(IEnumerable<DllRole> roles)
    {
        lock (_gate)
        {
            return [.. roles.Select(role => (role, Resolve(role)))];
        }
    }

    /// <summary>The path to load for <paramref name="role"/>, checked to be an x64 DLL.</summary>
    public string Resolve(DllRole role)
    {
        lock (_gate)
        {
            var name = CoreDlls.FileName(role);
            var path = _settings.Source == DllSource.Local ? CopyLocal(name) : FromRelease(name);
            if (PeImage.CheckX64(path, dll: true) is { } problem)
            {
                throw new DllException(problem);
            }

            return path;
        }
    }

    private string FromRelease(string name)
    {
        if (_releaseFolder is null)
        {
            throw new DllException($"No {_settings.Repository} release is downloaded, so there's no {name}{(Problem is null ? "" : $": {Problem}")}. Check for updates, or use a local DLL folder in Settings.");
        }

        var path = Path.Combine(_releaseFolder, name);
        if (!IsGone(path))
        {
            return path;
        }

        throw new DllException(ReadMarker(_releaseFolder) is { } marker && Gone(_releaseFolder, marker).Contains(name, StringComparer.OrdinalIgnoreCase)
            ? $"{name} is gone from {_releaseFolder} or empty, probably because of an antivirus: allow that folder there, then Check for updates downloads it again"
            : $"Release {ReleaseTag} has no {name}");
    }

    // The game loads a copy, so the build output isn't locked while servers run and every restart picks up a new build.
    private string CopyLocal(string name)
    {
        if (_settings.LocalFolder.Length == 0)
        {
            throw new DllException("No local DLL folder is set (Settings → Core DLLs)");
        }

        var source = Path.Combine(_settings.LocalFolder, name);
        if (!File.Exists(source))
        {
            throw new DllException($"{source} doesn't exist");
        }

        string hash;
        using (var file = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            hash = Convert.ToHexStringLower(SHA256.HashData(file));
        }

        var folder = Path.Combine(_paths.LocalDlls, hash[..16]);
        var target = Path.Combine(folder, name);
        if (File.Exists(target))
        {
            return target;
        }

        Directory.CreateDirectory(folder);
        File.Copy(source, target + ".tmp", true);
        var pdb = Path.ChangeExtension(source, ".pdb");
        if (File.Exists(pdb))
        {
            File.Copy(pdb, Path.Combine(folder, Path.GetFileName(pdb)), true);
        }

        File.Move(target + ".tmp", target, true);
        _log($"Copied {source} ({hash[..16]})");
        return target;
    }

    /// <summary>Removes local copies no process has loaded and all but the two newest releases. Files in use are skipped.</summary>
    public void CleanUp()
    {
        if (Directory.Exists(_paths.LocalDlls))
        {
            foreach (var folder in Directory.EnumerateDirectories(_paths.LocalDlls))
            {
                TryDelete(folder);
            }
        }

        if (Directory.Exists(_paths.ReleaseDlls))
        {
            var old = Directory.EnumerateDirectories(_paths.ReleaseDlls)
                .OrderByDescending(folder => ReadMarker(folder)?.PublishedAt ?? DateTimeOffset.MinValue)
                .Skip(2);
            foreach (var folder in old)
            {
                TryDelete(folder);
            }
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string SafeName(string tag) => string.Concat(tag.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));

    private sealed record ReleaseMarker(string Tag, DateTimeOffset PublishedAt, List<string> Assets);
}
