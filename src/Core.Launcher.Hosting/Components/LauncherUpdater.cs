using System.Reflection;

namespace Core.Launcher.Hosting.Components;

/// <summary>
/// Updates CoreLauncher.exe from the launcher's own latest release: the new exe is downloaded beside the running one and
/// checked, the running one is renamed to .old (Windows allows renaming a running exe), the new one takes its name, and
/// the launcher restarts. The .old file is removed on the next start.
/// </summary>
public sealed class LauncherUpdater
{
    public const string Repository = "PongooDev/Core-Launcher";
    public const string AssetName = "CoreLauncher.exe";

    private static readonly TimeSpan PartialKept = TimeSpan.FromDays(3);
    private const int DownloadAttempts = 3;

    private readonly SemaphoreSlim _preparing = new(1, 1);
    private volatile CancellationTokenSource? _ahead;
    private readonly GitHubClient _github;
    private readonly Action<string> _log;

    /// <param name="assetName">The release asset that replaces the running exe: CoreLauncher.exe for the launcher, CoreServerHost.exe for the CLI server hoster.</param>
    public LauncherUpdater(GitHubClient github, Version current, string? executable, Action<string> log, string assetName = AssetName)
    {
        _github = github;
        Current = current;
        Executable = executable;
        _log = log;
        Asset = assetName;
    }

    public string Asset { get; }

    public Version Current { get; }

    /// <summary>The running CoreLauncher.exe, or null when this isn't a published single-file build (then it never updates itself).</summary>
    public string? Executable { get; }

    public Release? Available { get; private set; }

    public static Version RunningVersion => typeof(LauncherUpdater).Assembly.GetName().Version is { } version ? new Version(version.Major, version.Minor, version.Build) : new Version(0, 0, 0);

    /// <summary>The exe to update: only a published single-file build, whose assemblies have no file location of their own.</summary>
    public static string? PublishedExecutable(Assembly app) => string.IsNullOrEmpty(app.Location) ? Environment.ProcessPath : null;

    public async Task<Release?> CheckAsync(CancellationToken cancellation)
    {
        var release = await _github.LatestReleaseAsync(Repository, cancellation);
        Available = release is not null && ParseVersion(release.Tag) is { } version && version > Current && release.Asset(Asset) is not null ? release : null;
        if (Available is not null)
        {
            _log($"Core Launcher {Available.Tag} is available (running {Current.ToString(3)})");
        }

        return Available;
    }

    /// <summary>
    /// Downloads and checks the new exe without installing it, so that <see cref="InstallAsync"/> only has to swap it in.
    /// Does nothing when it is already there; one that was cancelled goes on where it stopped. An install cancels it and
    /// takes the download over, so that the player sees its progress.
    /// </summary>
    public async Task PrepareAsync(Release release, IProgress<string>? progress, CancellationToken cancellation, Action<long, long?>? received = null)
    {
        await _preparing.WaitAsync(cancellation);
        var ahead = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        _ahead = ahead;
        try
        {
            await DownloadAsync(release, progress, ahead.Token, received);
        }
        finally
        {
            // Not disposed: an install may be cancelling it right now.
            _ahead = null;
            _preparing.Release();
        }
    }

    private async Task<string> DownloadAsync(Release release, IProgress<string>? progress, CancellationToken cancellation, Action<long, long?>? received = null)
    {
        var executable = Executable ?? throw new InvalidOperationException("Only a published CoreLauncher.exe can update itself");
        var asset = release.Asset(Asset) ?? throw new InvalidOperationException($"Release {release.Tag} has no {Asset}");
        var downloaded = executable + ".new";
        if (asset.Sha256 is null || !File.Exists(downloaded) || await Downloads.Sha256Async(downloaded, cancellation) != asset.Sha256)
        {
            await _github.DownloadAssetAsync(asset, downloaded, progress, cancellation, DownloadAttempts, received);
            Downloads.DeletePartials(downloaded, TimeSpan.Zero);
        }

        return downloaded;
    }

    /// <summary>Puts the new exe in place of the running one. The caller restarts the launcher afterwards.</summary>
    public async Task InstallAsync(Release release, IProgress<string>? progress, CancellationToken cancellation)
    {
        _ahead?.Cancel();
        await _preparing.WaitAsync(cancellation);
        try
        {
            var downloaded = await DownloadAsync(release, progress, cancellation);
            Swap(Executable!, downloaded);
            _log($"Core Launcher {release.Tag} installed; restarting");
        }
        finally
        {
            _preparing.Release();
        }
    }

    public static void Swap(string executable, string downloaded)
    {
        var old = executable + ".old";
        File.Move(executable, old, true);
        try
        {
            File.Move(downloaded, executable);
        }
        catch
        {
            File.Move(old, executable);
            throw;
        }
    }

    /// <summary>Puts the previous exe back when Windows won't start the new one (an antivirus blocks it).</summary>
    public static void Undo(string executable)
    {
        var old = executable + ".old";
        if (File.Exists(old))
        {
            File.Move(old, executable, true);
        }
    }

    public static void CleanUp(string? executable)
    {
        if (executable is null)
        {
            return;
        }

        // A download that isn't installed yet stays a few days, finished or not: the next try goes on from there.
        Downloads.DeletePartials(executable + ".new", PartialKept);
        foreach (var leftover in new[] { executable + ".old", executable + ".new", executable + ".new.download" })
        {
            try
            {
                if (leftover != executable + ".new" || DateTime.UtcNow - File.GetLastWriteTimeUtc(leftover) > PartialKept)
                {
                    File.Delete(leftover);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>"v1.2.3", "1.2.3" or "v1.2.3-beta" → 1.2.3; anything else → null.</summary>
    public static Version? ParseVersion(string tag)
    {
        var text = tag.TrimStart('v', 'V').Split('-', '+')[0];
        return Version.TryParse(text, out var version) ? new Version(version.Major, version.Minor, Math.Max(version.Build, 0)) : null;
    }
}
