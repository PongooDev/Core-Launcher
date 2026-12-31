using System.Text.Json;
using System.Text.Json.Serialization;
using Core.Launcher.Hosting.Builds;

namespace Core.Launcher.Hosting.Settings;

public sealed class SettingsStore
{
    public const int MaxInstances = 16;

    /// <summary>
    /// 1: -FORCELOGFLUSH is removed from every saved build's arguments. Cert's defaults had it (from run_server.py), and
    /// it can deadlock the game before its first log line: every line's Flush() holds FAsyncWriter's buffer lock and
    /// waits for the writer thread, which can be waiting for that lock in its periodic flush (CoreV2 session,
    /// 2026-10-19: about 2 runs in 3 stalled with it, 4 in 4 started without it). Core's own logs flush themselves.
    /// 2: every build records its changelist, and Cert servers get -McpRegion=NA (<see cref="KnownBuilds.CertServerRegion"/>).
    /// 3: Core knows 1.2 (<see cref="KnownBuilds.Fortnite12"/>, support in progress), so a 1.2 build added while it was
    /// unsupported becomes the known one (<see cref="KnownBuilds.MakeKnown"/>: it keeps its path and options and loses
    /// CoreDefaultsAdded). Builds still named what an earlier launcher made up ("Cert CL-3532353",
    /// "Fortnite Cert CL-3541083") take the known build's name (<see cref="KnownBuilds.CurrentName"/>); names set by
    /// hand stay.
    /// 4: Host a Creative server too (<see cref="ServerSettings.HostCreative"/>) is turned on once. v1.8.3 added it off and
    /// saved false whether or not the player chose it, so an explicit off can't be told apart; a player who wants it off
    /// turns it off again and it stays off.
    /// 5: v1.9.1 knew 14.20 by its folder's changelist, not its exe's (<see cref="KnownBuilds.Fortnite1420"/>), so it added
    /// the build as unsupported. Such a build becomes the known one and takes its name, as 1.2's did in 3.
    /// 6: The Zero Crisis Finale server (<see cref="ServerSettings.HostZeroCrisisFinale"/>) is turned on once, as Creative's was in 4.
    /// </summary>
    public const int CurrentVersion = 6;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public SettingsStore(string path)
    {
        _path = path;
    }

    public string FilePath => _path;

    /// <summary>The copy of the settings <see cref="Save"/> keeps, for when the file itself can't be read.</summary>
    public string BackupPath => _path + ".bak";

    /// <summary>Where <see cref="Load"/> puts a settings file that isn't one, so the next save doesn't destroy it.</summary>
    public string DamagedPath => _path + ".damaged";

    /// <summary>What <see cref="Load"/> had to do about unreadable settings, for the log; null when they were fine.</summary>
    public string? Recovered { get; private set; }

    /// <summary>
    /// The saved settings, or the defaults when there are none. A file that can't be read (left empty or full of zeroes by
    /// a bluescreen or power cut) is set aside and the backup is used; without one this throws, as it did.
    /// </summary>
    public LauncherSettings Load()
    {
        Recovered = null;
        if (!File.Exists(_path))
        {
            return new LauncherSettings();
        }

        LauncherSettings settings;
        try
        {
            settings = Read(_path);
            if (!File.Exists(BackupPath))
            {
                TryCopy(_path, BackupPath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            var kept = exception is JsonException && TryCopy(_path, DamagedPath) ? $"; it is kept as {DamagedPath}" : "";
            try
            {
                settings = Read(BackupPath);
            }
            catch (Exception backup) when (backup is IOException or UnauthorizedAccessException or JsonException)
            {
                throw new IOException(exception.Message + kept, exception);
            }

            Recovered = $"Couldn't read {_path} ({exception.Message}){kept}. Using its backup, {BackupPath}";
        }

        if (settings.Version < CurrentVersion)
        {
            Migrate(settings, settings.Version);
            try
            {
                Save(settings);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // They were read: a full disk is no reason to start from the defaults. The next start migrates them again.
            }
        }

        Normalize(settings);
        return settings;
    }

    private static void Migrate(LauncherSettings settings, int from)
    {
        foreach (var build in settings.Builds ?? [])
        {
            build.ClientArguments ??= "";
            build.ServerArguments ??= "";
            if (from < 1)
            {
                build.ClientArguments = WithoutSwitch(build.ClientArguments, "-FORCELOGFLUSH");
                build.ServerArguments = WithoutSwitch(build.ServerArguments, "-FORCELOGFLUSH");
            }

            if (from < 2)
            {
                if (build.Changelist == 0)
                {
                    build.Changelist = BuildVersion.Read(build.Path ?? "")?.Changelist
                        ?? (build.Name?.Contains($"CL-{KnownBuilds.Cert}", StringComparison.OrdinalIgnoreCase) == true ? KnownBuilds.Cert : 0);
                }

                if (build.Changelist == KnownBuilds.Cert && !build.ServerArguments.Contains("-McpRegion=", StringComparison.OrdinalIgnoreCase))
                {
                    build.ServerArguments = (build.ServerArguments + " " + KnownBuilds.CertServerRegion).Trim();
                }
            }

            if ((from < 3 && build.Changelist == KnownBuilds.Fortnite12) || (from < 5 && build.Changelist == KnownBuilds.Fortnite1420))
            {
                build.ClientDlls ??= [];
                build.ServerDlls ??= [];
                KnownBuilds.MakeKnown(build);
            }
        }

        if (settings.Builds is { } builds)
        {
            RenameGeneratedNames(settings, builds, build => from < 3 || (from < 5 && build.Changelist == KnownBuilds.Fortnite1420));
        }

        if (from < 4)
        {
            settings.Servers ??= new ServerSettings();
            settings.Servers.HostCreative = true;
        }

        // v2.0.16 saved it off for everyone.
        if (from < 6)
        {
            settings.Servers ??= new ServerSettings();
            settings.Servers.HostZeroCrisisFinale = true;
        }
    }

    /// <summary>Gives the wanted builds still named what an earlier launcher made up the known build's name, keeping names unique and the selection.</summary>
    private static void RenameGeneratedNames(LauncherSettings settings, List<BuildSettings> builds, Func<BuildSettings, bool> wanted)
    {
        var selected = settings.FindSelectedBuild();
        foreach (var build in builds.Where(wanted))
        {
            if (KnownBuilds.CurrentName(build.Name ?? "", build.Changelist) is not { } name)
            {
                continue;
            }

            var known = KnownBuilds.NameOf(build.Changelist)!;
            for (var copy = 2; builds.Any(other => other != build && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)); ++copy)
            {
                name = $"{known} ({copy})";
            }

            build.Name = name;
            if (build == selected)
            {
                settings.SelectedBuild = name;
            }
        }
    }

    private static string WithoutSwitch(string arguments, string name) =>
        string.Join(' ', arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(argument => !argument.Equals(name, StringComparison.OrdinalIgnoreCase)));

    public void Save(LauncherSettings settings)
    {
        Normalize(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(JsonSerializer.SerializeToUtf8Bytes(settings, Options));
            // To the disk before it takes the settings' name: Windows can write the rename first, and a power cut in
            // between leaves an empty file.
            file.Flush(flushToDisk: true);
        }

        File.Move(temporary, _path, true);
        TryCopy(_path, BackupPath);
    }

    private static LauncherSettings Read(string path) =>
        JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(path), Options) ?? new LauncherSettings();

    private static bool TryCopy(string from, string to)
    {
        try
        {
            File.Copy(from, to, true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static LauncherSettings Clone(LauncherSettings settings) =>
        JsonSerializer.Deserialize<LauncherSettings>(JsonSerializer.Serialize(settings, Options), Options)!;

    /// <summary>Whether both would be saved as the same file.</summary>
    public static bool Same(LauncherSettings left, LauncherSettings right) =>
        JsonSerializer.Serialize(left, Options) == JsonSerializer.Serialize(right, Options);

    private static void Normalize(LauncherSettings settings)
    {
        settings.Version = CurrentVersion;
        settings.Builds ??= [];
        settings.Dlls ??= new DllSettings();
        settings.Backend ??= new BackendSettings();
        settings.Servers ??= new ServerSettings();
        settings.PlayerName = settings.PlayerName?.Trim() ?? "";
        settings.Password = settings.Password?.Trim() ?? "";
        settings.Servers.Instances = Math.Clamp(settings.Servers.Instances, 0, MaxInstances);
        settings.Servers.BattleRoyaleInstances = Math.Clamp(settings.Servers.BattleRoyaleInstances, 0, MaxInstances);
        settings.Servers.ReadyTimeoutSeconds = Math.Max(0, settings.Servers.ReadyTimeoutSeconds);
        settings.Servers.RemoteName = settings.Servers.RemoteName?.Trim() ?? "";
        settings.Backend.Port = Math.Clamp(settings.Backend.Port, 0, 65535);
        settings.Backend.Remote ??= new RemoteBackend();
        settings.Backend.SavedRemotes ??= [];
        settings.Backend.SavedRemotes.RemoveAll(remote => remote is null);
        foreach (var remote in settings.Backend.SavedRemotes.Append(settings.Backend.Remote))
        {
            remote.Name = remote.Name?.Trim() ?? "";
            remote.Address = remote.Address?.Trim() ?? "";
        }
        foreach (var build in settings.Builds)
        {
            build.ClientDlls ??= [];
            build.ServerDlls ??= [];
            build.ExtraServers = Math.Clamp(build.ExtraServers, 0, MaxInstances);
        }
    }
}
