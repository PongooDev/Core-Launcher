using System.Globalization;
using System.Text.Json;

namespace Core.Launcher.Hosting.Components;

/// <summary>A release asset the manifest names: its file name, download URL, SHA-256 and size.</summary>
public sealed record ServerAssetsFile(string File, string Url, string Sha256, long Size);

/// <summary>
/// One build's server assets pak in the Core-ServerAssets manifest, and its <see cref="Sig"/>: the signature file a
/// build that signs its paks needs next to every pak (null for builds that don't). From 14.40 the assets themselves are in
/// an IoStore container next to the pak, <see cref="Utoc"/> and <see cref="Ucas"/>: both or neither.
/// </summary>
public sealed record ServerAssetsEntry(int Changelist, string Version, string Pak, string Url, string Sha256, long Size, IReadOnlyList<string> Contents, ServerAssetsFile? Sig = null, ServerAssetsFile? Utoc = null, ServerAssetsFile? Ucas = null)
{
    /// <summary>The files installed next to the pak under its name, by extension.</summary>
    public IEnumerable<(string Extension, ServerAssetsFile File)> Beside
    {
        get
        {
            foreach (var (extension, file) in new[] { (".sig", Sig), (".utoc", Utoc), (".ucas", Ucas) })
            {
                if (file is not null)
                {
                    yield return (extension, file);
                }
            }
        }
    }
}

/// <summary>
/// Core-ServerAssets' manifest.json: <c>{ "schema": 1, "builds": { "&lt;changelist&gt;": { "version", "pak", "url",
/// "sha256", "size", "contents", "sig"?, "utoc"?, "ucas"? } } }</c>, where the optional ones are <c>{ "file", "url", "sha256", "size" }</c>.
/// </summary>
public sealed record ServerAssetsManifest(int Schema, IReadOnlyDictionary<int, ServerAssetsEntry> Builds)
{
    /// <summary>
    /// The newest schema this launcher reads. Schema 2 added <c>sig</c>, and a manifest with a sig must say schema 2:
    /// launchers before 1.0.14 would ignore a sig, installing a pak its build refuses to start with, but they (and
    /// 1.0.14) read only schema 1, so on schema 2 they read no manifest at all and install nothing.
    /// </summary>
    public const int SupportedSchema = 2;

    /// <summary>The first schema with <c>sig</c>.</summary>
    public const int SigSchema = 2;

    /// <summary>
    /// The newest schema of containers.json, the same format for the builds whose assets are in an IoStore container: every
    /// entry has <c>utoc</c> and <c>ucas</c>. They have a file of their own because launchers before it would install the
    /// empty pak alone, and a newer schema in manifest.json would cut those launchers off from every other build's assets.
    /// </summary>
    public const int SupportedContainersSchema = 1;

    /// <summary>A manifest that lists nothing.</summary>
    public static ServerAssetsManifest Empty { get; } = new(1, new Dictionary<int, ServerAssetsEntry>());

    public ServerAssetsEntry? For(int changelist) => Builds.GetValueOrDefault(changelist);

    /// <summary>Reads a manifest, refusing it (<see cref="InvalidDataException"/>) unless every entry is complete and safe to download.</summary>
    /// <param name="containers">Whether it is containers.json.</param>
    public static ServerAssetsManifest Parse(string json, bool containers = false)
    {
        var name = containers ? "containers.json" : "manifest.json";
        var supported = containers ? SupportedContainersSchema : SupportedSchema;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out var schemaValue) || !schemaValue.TryGetInt32(out var schema))
            {
                throw new InvalidDataException($"{name} has no schema");
            }

            if (schema < 1 || schema > supported)
            {
                throw new InvalidDataException($"{name} is schema {schema}; this launcher reads schemas 1 to {supported} (update the launcher)");
            }

            var builds = new Dictionary<int, ServerAssetsEntry>();
            if (root.TryGetProperty("builds", out var list))
            {
                if (list.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException($"{name}'s builds isn't an object");
                }

                foreach (var build in list.EnumerateObject())
                {
                    var changelist = ParseChangelist(name, build.Name);
                    builds[changelist] = ParseEntry(name, schema, changelist, build.Value, containers);
                }
            }

            return new ServerAssetsManifest(schema, builds);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"{name} isn't valid JSON: {exception.Message}", exception);
        }
    }

    private static int ParseChangelist(string list, string name) =>
        name.Length > 0 && name.All(char.IsAsciiDigit) && int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var changelist) && changelist > 0
            ? changelist
            : throw new InvalidDataException($"{list}: \"{name}\" isn't a changelist");

    private static ServerAssetsEntry ParseEntry(string list, int schema, int changelist, JsonElement entry, bool containers)
    {
        if (entry.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{list}: CL {changelist} isn't an object");
        }

        var pak = ParseFile(list, changelist, "pak", entry, "pak", ".pak");
        ServerAssetsFile? Beside(string what)
        {
            if (!entry.TryGetProperty(what, out var value))
            {
                return null;
            }

            return value.ValueKind == JsonValueKind.Object
                ? ParseFile(list, changelist, what, value, "file", "." + what)
                : throw new InvalidDataException($"{list}: CL {changelist}'s {what} isn't an object");
        }

        var (sig, utoc, ucas) = (Beside("sig"), Beside("utoc"), Beside("ucas"));
        if (sig is not null && !containers && schema < SigSchema)
        {
            throw new InvalidDataException($"manifest.json: CL {changelist} has a sig, which needs schema {SigSchema} (older launchers would install its pak without it)");
        }

        if (containers ? utoc is null || ucas is null : utoc is not null || ucas is not null)
        {
            throw new InvalidDataException(containers
                ? $"containers.json: CL {changelist} needs both a utoc and a ucas"
                : $"manifest.json: CL {changelist} has a container, which belongs in containers.json (older launchers would install its pak without it)");
        }

        var version = entry.TryGetProperty("version", out var versionValue) && versionValue.ValueKind == JsonValueKind.String ? versionValue.GetString() ?? "" : "";
        var contents = entry.TryGetProperty("contents", out var contentsValue) && contentsValue.ValueKind == JsonValueKind.Array
            ? contentsValue.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!).ToList()
            : [];
        return new ServerAssetsEntry(changelist, version, pak.File, pak.Url, pak.Sha256, pak.Size, contents, sig, utoc, ucas);
    }

    /// <summary>
    /// One downloadable file of an entry (<paramref name="what"/> is "pak", "sig", "utoc" or "ucas"): <paramref name="nameField"/>, a bare
    /// file name ending in <paramref name="extension"/>, and its url, sha256 and size.
    /// </summary>
    private static ServerAssetsFile ParseFile(string list, int changelist, string what, JsonElement element, string nameField, string extension)
    {
        string Text(string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
                ? text
                : throw new InvalidDataException($"{list}: CL {changelist}'s {what} has no {name}");

        var file = Text(nameField);
        if (!file.EndsWith(extension, StringComparison.OrdinalIgnoreCase) || file.IndexOfAny(['/', '\\', ':']) >= 0 || file.Contains("..", StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{list}: CL {changelist}'s {what} \"{file}\" isn't a {extension} file name");
        }

        // Only Core-ServerAssets' own releases: the manifest lives there, so a file from anywhere else is a mistake.
        var url = Text("url");
        // A url with .. in it starts like one of theirs and leads elsewhere.
        if (!url.StartsWith(ServerAssets.ReleaseUrlPrefix, StringComparison.Ordinal) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || !uri.AbsoluteUri.StartsWith(ServerAssets.ReleaseUrlPrefix, StringComparison.Ordinal) || url.Contains("..", StringComparison.Ordinal) || url.Contains("%2e", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{list}: CL {changelist}'s {what} url isn't a {ServerAssets.Repository} release download");
        }

        var sha256 = Text("sha256").ToLowerInvariant();
        if (sha256.Length != 64 || !sha256.All(char.IsAsciiHexDigit))
        {
            throw new InvalidDataException($"{list}: CL {changelist}'s {what} sha256 isn't 64 hex digits");
        }

        if (!element.TryGetProperty("size", out var sizeValue) || !sizeValue.TryGetInt64(out var size) || size <= 0)
        {
            throw new InvalidDataException($"{list}: CL {changelist}'s {what} has no size");
        }

        return new ServerAssetsFile(file, url, sha256, size);
    }
}

public enum ServerAssetsAction
{
    /// <summary>Nothing to do: nothing is installed and nothing should be.</summary>
    None,

    /// <summary>The installed pak is the manifest's.</summary>
    UpToDate,

    /// <summary>Download the manifest's pak (none installed, or the installed one differs).</summary>
    Install,

    /// <summary>Delete Core's pak: the feature is off or the manifest no longer lists the build.</summary>
    Remove,

    /// <summary>Leave the installed pak: the manifest couldn't be read, so there's no telling whether it's current.</summary>
    Keep,
}

public sealed record ServerAssetsDecision(ServerAssetsAction Action, string Reason);

/// <summary>An installed file's size and SHA-256.</summary>
public sealed record InstalledFile(long Size, string Sha256);

/// <summary>What is installed in a build's Paks folder under Core's name: the pak's size and SHA-256, and those of the files next to it, if any.</summary>
public sealed record InstalledPak(long Size, string Sha256, InstalledFile? Sig = null, InstalledFile? Utoc = null, InstalledFile? Ucas = null);

/// <summary>
/// Server-only assets for hosted servers (Core-ServerAssets): before a build's first server starts, reads the manifest,
/// and installs the build's verified pak (with its sig, when the manifest has one) into its FortniteGame\Content\Paks
/// under Core's own name, or removes them when the build is no longer listed or the feature is off. Only Core's own
/// files are ever written or deleted, and network
/// trouble never stops a server from starting.
/// </summary>
public sealed class ServerAssets
{
    public const string Repository = "PongooDev/Core-ServerAssets";

    public const string ManifestUrl = $"https://raw.githubusercontent.com/{Repository}/main/manifest.json";

    /// <summary>The builds whose assets are in an IoStore container (14.40 on); a repository without the file has none.</summary>
    public const string ContainersUrl = $"https://raw.githubusercontent.com/{Repository}/main/containers.json";

    public const string ReleaseUrlPrefix = $"https://github.com/{Repository}/releases/download/";

    /// <summary>Core's pak, before the platform: pakchunkCoreServerAssets-WindowsClient_P.pak.</summary>
    public const string PakPrefix = "pakchunkCoreServerAssets-";

    /// <summary>The start of every pak Core writes (server assets, Processes.ConfigPak's config), never a build's own.</summary>
    public const string CorePakPrefix = "pakchunkCore";

    public static readonly TimeSpan ManifestTimeout = TimeSpan.FromSeconds(15);

    /// <summary>A download fails when no byte arrives for this long (it is then tried again, resuming).</summary>
    public static readonly TimeSpan DownloadStallTimeout = TimeSpan.FromSeconds(60);

    /// <summary>How many times a download is tried: each try after a failure resumes the partial file.</summary>
    public const int DownloadAttempts = 5;

    /// <summary>The slowest line the overall cap allows for: 128 KiB/s.</summary>
    private const double SlowestBytesPerSecond = 128 * 1024;

    /// <summary>The overall cap on a download with its retries: ten minutes and the time <paramref name="size"/> takes at 128 KiB/s (about 2.5 hours for 1 GB).</summary>
    public static TimeSpan DownloadCap(long size) => TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(size / SlowestBytesPerSecond);

    /// <summary>The most often <see cref="ProgressChanged"/> is raised for byte counts (phase changes always raise it).</summary>
    public static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(250);

    private static readonly TimeSpan SpeedWindow = TimeSpan.FromSeconds(5);

    private readonly HttpClient _http;
    private readonly string _cacheFolder;
    private readonly KnownHashes _hashes;
    private readonly Action<string> _log;
    private readonly TimeProvider _time;
    private readonly TimeSpan _stallTimeout;
    private readonly Func<int, TimeSpan>? _retryDelay;
    private readonly Lock _gate = new();
    private string? _key;

    // The builds and settings checked since the last Reset: with servers of several builds (Core-Launcher #18) each
    // build is checked once, one at a time, instead of every check starting over for the other build.
    private readonly HashSet<string> _checked = [];
    private Task<string>? _check;
    private (string BuildRoot, int Changelist, bool Enabled, CancellationToken Cancellation)? _last;
    private ServerAssetsProgress _progress = ServerAssetsProgress.None;
    private long _raised;
    private readonly Queue<(long Time, long Bytes)> _samples = new();

    /// <param name="stallTimeout">Overrides <see cref="DownloadStallTimeout"/> (tests).</param>
    /// <param name="time">The clock for speeds and the progress throttle (tests).</param>
    /// <param name="retryDelay">Overrides the wait between download tries (tests).</param>
    public ServerAssets(HttpClient http, string cacheFolder, Action<string> log, TimeSpan? stallTimeout = null, TimeProvider? time = null, Func<int, TimeSpan>? retryDelay = null)
    {
        _http = http;
        _cacheFolder = cacheFolder;
        _hashes = new KnownHashes(Path.Combine(cacheFolder, "hashes.json"));
        _log = log;
        _time = time ?? TimeProvider.System;
        _stallTimeout = stallTimeout ?? DownloadStallTimeout;
        _retryDelay = retryDelay;
    }

    /// <summary>The last good manifest, used when GitHub can't be reached.</summary>
    public string CachedManifest => Path.Combine(_cacheFolder, "manifest.json");

    /// <summary>The last good containers.json, used likewise.</summary>
    public string CachedContainers => Path.Combine(_cacheFolder, "containers.json");

    /// <summary>What the last check did, for the server logs; empty until one has finished.</summary>
    public string Status
    {
        get
        {
            lock (_gate)
            {
                return _check is { IsCompletedSuccessfully: true } check ? check.Result : "";
            }
        }
    }

    /// <summary>Raised when a check finishes.</summary>
    public event Action? Checked;

    /// <summary>Where the check is: phase, bytes, speed and time left (<see cref="ServerAssetsProgress.None"/> before the first).</summary>
    public ServerAssetsProgress Progress
    {
        get
        {
            lock (_gate)
            {
                return _progress;
            }
        }
    }

    /// <summary>
    /// Raised when <see cref="Progress"/> changes: at once for a new phase, at most every <see cref="ProgressInterval"/>
    /// for byte counts. Raised on whichever thread is downloading.
    /// </summary>
    public event Action? ProgressChanged;

    /// <summary>
    /// Runs the last check again, for after a failure: the partial download is resumed. Does nothing while a check is
    /// under way or before the first one. Servers already running keep starting without the pak until they restart.
    /// </summary>
    public void Retry()
    {
        lock (_gate)
        {
            if (_last is not { } last || _check is { IsCompleted: false })
            {
                return;
            }

            Begin(last.BuildRoot, last.Changelist, last.Enabled, last.Cancellation);
            _checked.Remove(_key!);
        }
    }

    private void Publish(ServerAssetsProgress progress, bool force)
    {
        lock (_gate)
        {
            _progress = progress;
            var now = _time.GetTimestamp();
            if (!force && _time.GetElapsedTime(_raised, now) < ProgressInterval)
            {
                return;
            }

            _raised = now;
        }

        ProgressChanged?.Invoke();
    }

    /// <summary>The download's state as <paramref name="received"/> of <paramref name="total"/> bytes arrive, with the speed over the last few seconds.</summary>
    private void Downloading(ServerAssetsEntry entry, string file, long received, long? total)
    {
        double speed = 0;
        TimeSpan? remaining = null;
        lock (_gate)
        {
            var now = _time.GetTimestamp();
            if (_samples.Count == 0 || _time.GetElapsedTime(_samples.Last().Time, now) >= TimeSpan.FromMilliseconds(100))
            {
                _samples.Enqueue((now, received));
            }

            while (_samples.Count > 2 && _time.GetElapsedTime(_samples.Peek().Time, now) > SpeedWindow)
            {
                _samples.Dequeue();
            }

            var oldest = _samples.Peek();
            var seconds = _time.GetElapsedTime(oldest.Time, now).TotalSeconds;
            if (seconds >= 1 && received > oldest.Bytes)
            {
                speed = (received - oldest.Bytes) / seconds;
                if (total is { } all && all > received)
                {
                    remaining = TimeSpan.FromSeconds((all - received) / speed);
                }
            }
        }

        Publish(new ServerAssetsProgress(ServerAssetsPhase.Downloading, entry.Version, file, received, total ?? 0, speed, remaining), received == total);
    }

    public static string PaksFolder(string buildRoot) => Path.Combine(buildRoot, "FortniteGame", "Content", "Paks");

    /// <summary>
    /// Core's pak name in <paramref name="paksFolder"/>: the build's own platform (pakchunk0-WindowsClient.pak gives
    /// WindowsClient), and _P, the engine's patch suffix, so it mounts above the client paks and its assets win over
    /// the stripped copies some of them hold.
    /// </summary>
    public static string PakFileName(string paksFolder) => $"{PakPrefix}{Platform(paksFolder)}_P.pak";

    /// <summary>
    /// The platform the build's own paks name (pakchunk0-WindowsClient.pak gives WindowsClient), WindowsClient when none
    /// does. Core's own paks (pakchunkCore...) are left out.
    /// </summary>
    public static string Platform(string paksFolder)
    {
        var platform = "WindowsClient";
        if (Directory.Exists(paksFolder))
        {
            var game = Directory.EnumerateFiles(paksFolder, "pakchunk*-*.pak")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(name => name is not null && !name.StartsWith(CorePakPrefix, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (game is not null)
            {
                var suffix = game[(game.LastIndexOf('-') + 1)..];
                suffix = suffix.EndsWith("_P", StringComparison.OrdinalIgnoreCase) ? suffix[..^2] : suffix;
                if (suffix.Length > 0 && suffix.All(char.IsAsciiLetterOrDigit))
                {
                    platform = suffix;
                }
            }
        }

        return platform;
    }

    /// <summary>
    /// Whether the build signs its paks: its own pakchunk0 has a .sig next to it, which such a build needs for every pak
    /// it mounts.
    /// </summary>
    public static bool SignsPaks(string paksFolder) =>
        Directory.Exists(paksFolder) && Directory.EnumerateFiles(paksFolder, "pakchunk0*.sig").Any();

    public static ServerAssetsDecision Decide(bool enabled, int changelist, ServerAssetsManifest? manifest, InstalledPak? installed)
    {
        if (!enabled)
        {
            return installed is null
                ? new(ServerAssetsAction.None, "turned off (Settings → Servers)")
                : new(ServerAssetsAction.Remove, "turned off (Settings → Servers)");
        }

        if (changelist <= 0)
        {
            return installed is null
                ? new(ServerAssetsAction.None, "the build's changelist is unknown")
                : new(ServerAssetsAction.Keep, "the build's changelist is unknown, keeping the installed pak");
        }

        if (manifest is null)
        {
            return installed is null
                ? new(ServerAssetsAction.None, "the manifest couldn't be read")
                : new(ServerAssetsAction.Keep, "the manifest couldn't be read, keeping the installed pak");
        }

        if (manifest.For(changelist) is not { } entry)
        {
            return installed is null
                ? new(ServerAssetsAction.None, $"none published for CL-{changelist} yet")
                : new(ServerAssetsAction.Remove, $"CL-{changelist} is no longer in the manifest");
        }

        // Up to date only when the pak matches and so do the files next to it: the manifest's, or none when it has none.
        if (installed is not null && Matches(installed.Size, installed.Sha256, entry.Size, entry.Sha256)
            && Same(installed.Sig, entry.Sig) && Same(installed.Utoc, entry.Utoc) && Same(installed.Ucas, entry.Ucas))
        {
            return new(ServerAssetsAction.UpToDate, $"{string.Join(" and ", entry.Beside.Select(beside => beside.File.File).Prepend(entry.Pak))} for CL-{changelist} is installed");
        }

        return new(ServerAssetsAction.Install, installed is null ? $"installing {entry.Pak} for CL-{changelist}" : $"updating to {entry.Pak} for CL-{changelist}");
    }

    private static bool Same(InstalledFile? installed, ServerAssetsFile? expected) =>
        expected is null ? installed is null : installed is not null && Matches(installed.Size, installed.Sha256, expected.Size, expected.Sha256);

    private static bool Matches(long size, string sha256, long expectedSize, string expectedSha256) =>
        size == expectedSize && string.Equals(sha256, expectedSha256, StringComparison.OrdinalIgnoreCase);

    /// <summary>The sig that goes with Core's pak: the same name with .sig, as the engine looks for it.</summary>
    public static string SigPath(string pakPath) => Path.ChangeExtension(pakPath, ".sig");

    /// <summary>
    /// Null once the server assets of this build and setting have been checked, otherwise why servers wait. The first
    /// call for a build (or after <see cref="Reset"/>) starts the check.
    /// </summary>
    public string? Pending(string buildRoot, int changelist, bool enabled, CancellationToken cancellation)
    {
        lock (_gate)
        {
            var key = $"{Path.GetFullPath(buildRoot)}|{changelist}|{enabled}";
            if (_checked.Contains(key))
            {
                return null;
            }

            if (_key != key && _check is { IsCompleted: false })
            {
                return "waiting for another build's server assets check";
            }

            if (_key != key || _check is null)
            {
                Begin(buildRoot, changelist, enabled, cancellation);
            }

            if (_check!.IsCompleted)
            {
                _checked.Add(key);
                return null;
            }

            return _progress.Describe() is { Length: > 0 } line ? line : "checking server assets";
        }
    }

    /// <summary>Starts a check; the caller holds the lock.</summary>
    private void Begin(string buildRoot, int changelist, bool enabled, CancellationToken cancellation)
    {
        _key = $"{Path.GetFullPath(buildRoot)}|{changelist}|{enabled}";
        _last = (buildRoot, changelist, enabled, cancellation);
        _samples.Clear();
        _progress = new ServerAssetsProgress(ServerAssetsPhase.Checking);
        var check = Task.Run(() => EnsureAsync(buildRoot, changelist, enabled, cancellation));
        _check = check;
        check.ContinueWith(_ => Checked?.Invoke(), TaskScheduler.Default);
    }

    /// <summary>
    /// Has the next check read the build's installed files in full, whatever is remembered of them: a server of the build
    /// didn't get ready, and a damaged pak is one reason.
    /// </summary>
    public void Doubt(string buildRoot) => _hashes.Forget(PaksFolder(buildRoot));

    /// <summary>Makes the next <see cref="Pending"/> check again (settings changed).</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _key = null;
            _checked.Clear();
        }
    }

    /// <summary>Installs, keeps or removes the build's pak; returns what it did. Never throws: failures are logged and returned.</summary>
    public async Task<string> EnsureAsync(string buildRoot, int changelist, bool enabled, CancellationToken cancellation)
    {
        string result;
        try
        {
            Publish(new ServerAssetsProgress(ServerAssetsPhase.Checking), true);
            result = await EnsureCoreAsync(buildRoot, changelist, enabled, cancellation);
            Publish(ServerAssetsProgress.None with { Phase = ServerAssetsPhase.Done }, true);
        }
        catch (Exception exception)
        {
            var reason = exception is OperationCanceledException && !cancellation.IsCancellationRequested ? "took too long" : exception.Message;
            result = $"skipped ({reason}); the server starts without them";
            Publish(new ServerAssetsProgress(ServerAssetsPhase.Failed, Progress.Version, Progress.File, Error: reason), true);
        }

        _log($"Server assets: {result}");
        return result;
    }

    private async Task<string> EnsureCoreAsync(string buildRoot, int changelist, bool enabled, CancellationToken cancellation)
    {
        var paks = PaksFolder(buildRoot);
        if (!Directory.Exists(paks))
        {
            return $"skipped: {paks} doesn't exist";
        }

        var destination = Path.Combine(paks, PakFileName(paks));
        var installed = await InstalledAsync(destination, cancellation);
        var manifest = enabled && changelist > 0 ? await ManifestAsync(cancellation) : null;
        if (manifest is not null && manifest.For(changelist) is null)
        {
            manifest = await ContainersAsync(cancellation);
        }

        if (installed is null)
        {
            // No pak: a sig, a container or an unfinished download left behind on its own goes, except the partial files
            // that the manifest's entry resumes.
            Remove(paks, manifest?.For(changelist) is { } wanted ? Partials(wanted, destination) : null);
        }

        var decision = Decide(enabled, changelist, manifest, installed);
        switch (decision.Action)
        {
            case ServerAssetsAction.Remove:
                Remove(paks);
                return $"removed {Path.GetFileName(destination)}{(installed?.Sig is null ? "" : $" and {Path.GetFileName(SigPath(destination))}")}{(installed?.Utoc is null && installed?.Ucas is null ? "" : " with its container")}: {decision.Reason}";
            case ServerAssetsAction.Install:
                var entry = manifest!.For(changelist)!;
                Publish(new ServerAssetsProgress(ServerAssetsPhase.Downloading, entry.Version, entry.Pak, 0, entry.Size), true);
                Remove(paks, Partials(entry, destination), partialsOnly: true);
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                {
                    timeout.CancelAfter(DownloadCap(entry.Size + entry.Beside.Sum(beside => beside.File.Size)));
                    await InstallAsync(entry, destination, timeout.Token);
                }

                var sig = string.Concat(entry.Beside.Select(beside => $", with {Path.GetFileName(Path.ChangeExtension(destination, beside.Extension))} ({beside.File.Size} bytes, SHA-256 {beside.File.Sha256})"));
                return $"{decision.Reason}: installed {Path.GetFileName(destination)} ({entry.Size} bytes, SHA-256 {entry.Sha256}{sig}; {string.Join(", ", entry.Contents)})";
            default:
                return decision.Action == ServerAssetsAction.UpToDate ? $"{decision.Reason} as {Path.GetFileName(destination)}" : $"none: {decision.Reason}";
        }
    }

    private static string PartialPath(string path, string sha256) => Downloads.PartialPath(path, sha256);

    /// <summary>Core's pak and the files that can be next to it, in the order they are taken away.</summary>
    private static readonly string[] Extensions = [".pak", ".sig", ".utoc", ".ucas"];

    /// <summary>The names of an entry's unfinished downloads.</summary>
    private static List<string> Partials(ServerAssetsEntry entry, string destination) =>
        [.. entry.Beside.Select(beside => Path.GetFileName(PartialPath(Path.ChangeExtension(destination, beside.Extension), beside.File.Sha256))), Path.GetFileName(PartialPath(destination, entry.Sha256))];

    private DownloadOptions Options(ServerAssetsEntry entry, string file, long size) => new()
    {
        StallTimeout = _stallTimeout,
        Resume = true,
        Attempts = DownloadAttempts,
        RetryDelay = _retryDelay,
        Received = (received, total) => Downloading(entry, file, received, total ?? size),
        Hashed = (hashed, total) => Publish(new ServerAssetsProgress(ServerAssetsPhase.Verifying, entry.Version, file, hashed, total), hashed == total),
        Retrying = (attempt, exception) => _log($"Server assets: {file}: {exception.Message}; trying again ({attempt + 1} of {DownloadAttempts}), resuming"),
    };

    /// <summary>
    /// Installs the entry's pak, and the files next to it when it has any, as one: all are downloaded to temporary files and
    /// checked against the manifest before any is moved into place, so a pak never sits in the Paks folder without its sig
    /// (on a build that signs its paks, the engine refuses to start with an unsigned pak) or its container. A file that fails
    /// to download part way stays as a partial file for the next try to resume; one that fails its checks is deleted.
    /// </summary>
    private async Task InstallAsync(ServerAssetsEntry entry, string destination, CancellationToken cancellation)
    {
        var pakTemporary = PartialPath(destination, entry.Sha256);
        var beside = entry.Beside.Select(item => (item.File, Destination: Path.ChangeExtension(destination, item.Extension)))
            .Select(item => (item.File, item.Destination, Temporary: PartialPath(item.Destination, item.File.Sha256))).ToList();
        await DownloadAsync(entry, entry.Pak, entry.Url, pakTemporary, entry.Size, entry.Sha256, cancellation);
        foreach (var (file, _, temporary) in beside)
        {
            _samples.Clear();
            await DownloadAsync(entry, file.File, file.Url, temporary, file.Size, file.Sha256, cancellation);
        }

        // All verified. The old pak goes before the files next to it, and the new ones come before their pak, so at no point
        // is a pak installed without the files it needs; one left from an older entry goes when the new one has none. The old
        // files are only set aside, and come back when a move fails (a server or an antivirus has one open). The name they
        // get is an unfinished download's, so that a launcher that ended here has them removed by the next check.
        Publish(new ServerAssetsProgress(ServerAssetsPhase.Installing, entry.Version, entry.Pak, entry.Size, entry.Size), true);
        var aside = new List<(string Path, string Aside)>();
        var placed = new List<string>();
        try
        {
            foreach (var old in Extensions.Select(extension => Path.ChangeExtension(destination, extension)).Where(File.Exists))
            {
                File.Move(old, old + ".old.download", true);
                aside.Add((old, old + ".old.download"));
            }

            foreach (var (temporary, target) in beside.Select(item => (item.Temporary, item.Destination)).Append((pakTemporary, destination)))
            {
                File.Move(temporary, target);
                placed.Add(target);
            }
        }
        catch
        {
            try
            {
                placed.ForEach(File.Delete);
                foreach (var (path, old) in Enumerable.Reverse(aside))
                {
                    File.Move(old, path); // the pak last, and not at all when a file it needs can't come back
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log($"Server assets: couldn't put the installed files back ({exception.Message})");
            }

            throw;
        }

        foreach (var (_, old) in aside)
        {
            try
            {
                File.Delete(old);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log($"Server assets: couldn't delete {Path.GetFileName(old)} ({exception.Message}); it isn't used");
            }
        }
    }

    private async Task DownloadAsync(ServerAssetsEntry entry, string file, string url, string temporary, long size, string sha256, CancellationToken cancellation)
    {
        try
        {
            await Downloads.VerifiedAsync(_http, url, temporary, file, size, sha256, null, cancellation, Options(entry, file, size));
        }
        catch (InvalidDataException)
        {
            // A finished download that isn't the manifest's is useless to resume.
            File.Delete(temporary);
            throw;
        }
    }

    private async Task<InstalledPak?> InstalledAsync(string path, CancellationToken cancellation)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        async Task<InstalledFile?> Beside(string extension)
        {
            var file = Path.ChangeExtension(path, extension);
            return File.Exists(file) ? new InstalledFile(new FileInfo(file).Length, await _hashes.Sha256Async(file, cancellation)) : null;
        }

        return new InstalledPak(
            new FileInfo(path).Length,
            await _hashes.Sha256Async(path, cancellation),
            await Beside(".sig"),
            await Beside(".utoc"),
            await Beside(".ucas"));
    }

    /// <summary>
    /// Deletes Core's pak, sig and container (any platform) and unfinished downloads of them from <paramref name="paksFolder"/>, and
    /// nothing else, except the file names in <paramref name="keep"/> (a partial download to resume); with
    /// <paramref name="partialsOnly"/>, only unfinished downloads. Paks go before sigs, so a failure part way never leaves a pak without its sig.
    /// </summary>
    public static int Remove(string paksFolder, IReadOnlyCollection<string>? keep = null, bool partialsOnly = false)
    {
        if (!Directory.Exists(paksFolder))
        {
            return 0;
        }

        string[] order = [.. Extensions, ".download"];
        var files = Directory.EnumerateFiles(paksFolder, PakPrefix + "*")
            .Select(file => (File: file, Rank: Array.FindIndex(order, ending => Path.GetFileName(file).EndsWith(ending, StringComparison.OrdinalIgnoreCase))))
            .Where(file => file.Rank >= 0 && (!partialsOnly || file.Rank == order.Length - 1) && keep?.Contains(Path.GetFileName(file.File), StringComparer.OrdinalIgnoreCase) != true)
            .OrderBy(file => file.Rank)
            .ToList();
        foreach (var (file, _) in files)
        {
            File.Delete(file);
        }

        return files.Count;
    }

    /// <summary>Removes Core's pak from every build given, for when the feature is turned off; failures are logged.</summary>
    public void RemoveFrom(IEnumerable<string> buildRoots)
    {
        foreach (var root in buildRoots.Where(root => root.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (Remove(PaksFolder(root)) > 0)
                {
                    _log($"Server assets: turned off, removed Core's pak from {PaksFolder(root)}");
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log($"Server assets: couldn't remove Core's pak from {PaksFolder(root)} ({exception.Message}); it goes when its servers next start");
            }
        }
    }

    /// <summary>The manifest from GitHub, cached when it parses; the cached copy when GitHub can't be reached; null without either.</summary>
    public Task<ServerAssetsManifest?> ManifestAsync(CancellationToken cancellation) => ReadAsync(ManifestUrl, CachedManifest, false, cancellation);

    /// <summary>containers.json, likewise; empty when the repository has none.</summary>
    public Task<ServerAssetsManifest?> ContainersAsync(CancellationToken cancellation) => ReadAsync(ContainersUrl, CachedContainers, true, cancellation);

    private async Task<ServerAssetsManifest?> ReadAsync(string url, string cache, bool containers, CancellationToken cancellation)
    {
        var name = containers ? "container manifest" : "manifest";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(ManifestTimeout);
            var json = await _http.GetStringAsync(url, timeout.Token);
            var manifest = ServerAssetsManifest.Parse(json, containers);
            try
            {
                Directory.CreateDirectory(_cacheFolder);
                await File.WriteAllTextAsync(cache + ".tmp", json, cancellation);
                File.Move(cache + ".tmp", cache, true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _log($"Server assets: couldn't cache the {name} ({exception.Message})");
            }

            return manifest;
        }
        catch (HttpRequestException exception) when (containers && exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return ServerAssetsManifest.Empty;
        }
        catch (Exception exception) when (!cancellation.IsCancellationRequested && exception is HttpRequestException or OperationCanceledException or InvalidDataException or IOException)
        {
            var why = exception is OperationCanceledException ? $"no answer in {ManifestTimeout.TotalSeconds:0} s" : exception.Message;
            if (File.Exists(cache))
            {
                try
                {
                    var cached = ServerAssetsManifest.Parse(await File.ReadAllTextAsync(cache, cancellation), containers);
                    _log($"Server assets: couldn't read the {name} ({why}); using the copy from {File.GetLastWriteTime(cache):yyyy-MM-dd HH:mm}");
                    return cached;
                }
                catch (Exception cacheException) when (cacheException is IOException or InvalidDataException)
                {
                    _log($"Server assets: the cached {name} is unreadable too ({cacheException.Message})");
                }
            }

            _log($"Server assets: couldn't read the {name} ({why})");
            return null;
        }
    }
}
