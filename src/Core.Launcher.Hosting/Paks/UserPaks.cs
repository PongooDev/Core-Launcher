using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Paks;

/// <summary>A pak the player added for a game version: its file name in the launcher's folder, and whether the game gets it.</summary>
public sealed record UserPak(string File, bool Enabled, long Size);

/// <summary>
/// The player's own paks (custom skins and so on), a list per game version, kept in the launcher's data folder: the files
/// a player adds are copied there and never changed or moved.
/// <para>
/// A build only mounts paks from three folders: Paks in the project's Content, its Saved and the engine's Content
/// (FPakPlatformFile::GetPakFolders, 7.40 0x25F9F90, 10.40 0x2DCB390, 13.00 0x449B0C0). -pakdir would be simpler, but no
/// exe looked at has it (1.7.2, 4.1, 5.41, 6.00, 7.40, 8.51, 10.40, 13.00). So while a client runs, the ones turned on are linked (copied when the build is on another drive) into
/// <see cref="FolderName"/> in its Content\Paks, which the engine searches with its subfolders. They get names of Core's
/// own: "pakchunkCore" is what CoreRedirect mounts early on 13.00 and later, and _&lt;n&gt;_P puts them over the game's
/// paks in the list's order. A build that signs its paks (3.0 on) needs a .sig beside each; 8.40 and later refuse it, and
/// CoreRedirect then mounts the pak unsigned, as it does Core's own.
/// </para>
/// <para>
/// Saved\Paks is searched too, but every Fortnite on the PC shares that folder, today's included: a pak left there after a
/// crash would load in Epic's game. In the build's folder it can only ever reach that build.
/// </para>
/// </summary>
public sealed partial class UserPaks
{
    /// <summary>The subfolder of a build's Content\Paks that only this class writes to, there only while its client runs.</summary>
    public const string FolderName = "CoreUserPaks";

    private const string PlacedPrefix = ServerAssets.CorePakPrefix + "UserPak-";

    private const string ListFile = "paks.json";

    private const int SigChunk = 64 * 1024;

    private static readonly JsonSerializerOptions ListOptions = new() { WriteIndented = true };

    private readonly string _root;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _uses = new(StringComparer.OrdinalIgnoreCase);
    private int _adding;

    public UserPaks(string root, Action<string> log)
    {
        _root = root;
        _log = log;
    }

    /// <summary>The folders paks were put in, one a line, so they are taken away again after a crash.</summary>
    private string PlacedRecord => Path.Combine(_root, "placed.txt");

    /// <summary>
    /// The first build whose engine refuses a pak Epic didn't sign (8.40, CoreV2's IPlatformFilePak.cpp). There
    /// CoreRedirect mounts the paks PreInit refused, in the client; older engines mount them in every process.
    /// </summary>
    public const int FirstRefusingUnsigned = KnownBuilds.Fortnite840;

    private static bool IgnoredBySigning(BuildSettings build) => build.Changelist >= FirstRefusingUnsigned && !build.ClientDlls.Contains(DllRole.Redirect);

    /// <summary>The launcher's folder for the build's version; builds of one version share it.</summary>
    public string FolderOf(BuildSettings build) => Path.Combine(_root, build.Changelist > 0 ? $"CL-{build.Changelist}"
        : $"Unknown-{Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(build.Path.ToUpperInvariant())))[..8]}");

    /// <summary>The version's paks in their order (a later one wins over an earlier one). A pak put in the folder by hand is listed last, off.</summary>
    public IReadOnlyList<UserPak> List(BuildSettings build)
    {
        lock (_gate)
        {
            var folder = FolderOf(build);
            if (!Directory.Exists(folder))
            {
                return [];
            }

            var onDisk = new DirectoryInfo(folder).EnumerateFiles("*.pak").OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var listed = Saved(folder);
            return
            [
                .. listed.Join(onDisk, pak => pak.File, file => file.Name, (pak, file) => pak with { File = file.Name, Size = file.Length }, StringComparer.OrdinalIgnoreCase),
                .. onDisk.Where(file => !listed.Any(pak => Same(pak.File, file.Name))).Select(file => new UserPak(file.Name, false, file.Length)),
            ];
        }
    }

    /// <summary>
    /// Copies a pak into the version's folder, turned on. Returns why it wasn't added, or null. The file itself is only
    /// read; one with a name already in the list gets a number.
    /// </summary>
    public string? Add(BuildSettings build, string source)
    {
        var name = Path.GetFileName(source);
        try
        {
            if (PakFile.Problem(source, PakFile.OfBuild(ServerAssets.PaksFolder(build.Path))) is { } problem)
            {
                return problem;
            }

            // Copied outside the lock: a big file takes a while, and the list can be read and the game started meanwhile.
            var folder = Directory.CreateDirectory(FolderOf(build)).FullName;
            var temporary = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
            lock (_gate)
            {
                _adding++;
            }

            try
            {
                File.Copy(source, temporary);
                lock (_gate)
                {
                    var paks = List(build);
                    var file = name;
                    for (var copy = 2; File.Exists(Path.Combine(folder, file)); copy++)
                    {
                        file = $"{Path.GetFileNameWithoutExtension(name)} ({copy}).pak";
                    }

                    File.Move(temporary, Path.Combine(folder, file));
                    Save(folder, [.. paks, new UserPak(file, true, 0)]);
                    _log($"Your paks: added {file} for {build.Name}");
                    return null;
                }
            }
            finally
            {
                lock (_gate)
                {
                    _adding--;
                }

                File.Delete(temporary);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"Couldn't add {name}: {exception.Message}";
        }
    }

    /// <summary>Turns a pak on or off, from the game's next start. Returns why it couldn't, or null.</summary>
    public string? SetEnabled(BuildSettings build, string file, bool enabled) => Change(build, file, (folder, paks) =>
        Save(folder, [.. paks.Select(pak => Same(pak.File, file) ? pak with { Enabled = enabled } : pak)]));

    /// <summary>Deletes the launcher's copy of a pak. Returns why it couldn't, or null.</summary>
    public string? Remove(BuildSettings build, string file) => Change(build, file, (folder, paks) =>
    {
        File.SetAttributes(Path.Combine(folder, file), FileAttributes.Normal);
        File.Delete(Path.Combine(folder, file));
        Save(folder, [.. paks.Where(pak => !Same(pak.File, file))]);
        _log($"Your paks: removed {file} from {build.Name}");
    });

    private string? Change(BuildSettings build, string file, Action<string, IReadOnlyList<UserPak>> change)
    {
        lock (_gate)
        {
            try
            {
                var paks = List(build);
                if (paks.Any(pak => Same(pak.File, file)))
                {
                    change(FolderOf(build), paks);
                }

                return null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return $"Couldn't change {file}: {exception.Message} Close the game first if it is running.";
            }
        }
    }

    /// <summary>
    /// Puts the version's paks that are on into the build for a client about to start, and takes them away once every
    /// client it was called for has ended (disposing what it returns). A second client of the build shares the first
    /// one's, which the game has open. Never throws: what goes wrong is told to <paramref name="tell"/>, and the client
    /// starts without that pak. Null, having touched nothing, when there is nothing to place.
    /// </summary>
    public IDisposable? Place(BuildSettings build, Action<string> tell)
    {
        lock (_gate)
        {
            var paks = ServerAssets.PaksFolder(build.Path);
            var target = Path.GetFullPath(Path.Combine(paks, FolderName));
            var running = _uses.GetValueOrDefault(target);
            try
            {
                if (running == 0)
                {
                    TakeAway(target);
                    var enabled = List(build).Where(pak => pak.Enabled).ToList();
                    if (enabled.Count == 0 || !Directory.Exists(paks))
                    {
                        return null;
                    }

                    if (IgnoredBySigning(build))
                    {
                        tell("Your paks: this build refuses them without CoreRedirect.dll (Settings → Builds → Core DLLs)");
                    }

                    PlaceAll(FolderOf(build), enabled, paks, target, tell);
                }
                else
                {
                    tell("Your paks: the same ones as the game already running from this build");
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                tell($"Your paks: couldn't put them into the game ({exception.Message}); it starts without them");
                TakeAway(target);
                return null;
            }

            _uses[target] = running + 1;
            return new Use(this, target);
        }
    }

    /// <summary>
    /// Takes away what a crash left in a build, or a server still had open, unless a client uses it now;
    /// <paramref name="gamesEnded"/> says none does any more (the launcher closed them).
    /// </summary>
    public void TakeAwayLeftovers(bool gamesEnded = false)
    {
        lock (_gate)
        {
            foreach (var target in Record().Where(target => gamesEnded || !_uses.ContainsKey(target)))
            {
                TakeAway(target);
            }

            if (_adding == 0)
            {
                DeleteUnfinishedCopies();
            }
        }
    }

    /// <summary>What <see cref="Add"/> had copied when the launcher was closed or crashed: up to the size of the pak, and never used.</summary>
    private void DeleteUnfinishedCopies()
    {
        try
        {
            foreach (var copy in Directory.Exists(_root) ? Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories) : [])
            {
                if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(copy), "N", out _))
                {
                    File.SetAttributes(copy, FileAttributes.Normal);
                    File.Delete(copy);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log($"Your paks: couldn't delete an unfinished copy ({exception.Message})");
        }
    }

    private void PlaceAll(string folder, List<UserPak> enabled, string paks, string target, Action<string> tell)
    {
        if (File.Exists(target) || (Directory.Exists(target) && File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint)))
        {
            throw new IOException($"{target} isn't a folder of the launcher's");
        }

        // Recorded first, so a crash at any point from here on is cleaned up.
        SaveRecord([.. Record().Where(placed => !Same(placed, target)), target]);
        Directory.CreateDirectory(target);
        var own = PakFile.OfBuild(paks);
        var signed = ServerAssets.SignsPaks(paks);
        for (var index = 0; index < enabled.Count; index++)
        {
            var pak = enabled[index];
            var source = Path.Combine(folder, pak.File);
            try
            {
                if (PakFile.Problem(source, own) is { } problem)
                {
                    tell($"Your paks: left out {pak.File}. {problem}");
                    continue;
                }

                // A read-only file's link couldn't be deleted again. This is the launcher's own copy, never the player's file.
                File.SetAttributes(source, FileAttributes.Normal);

                // The name goes with the content, so a file still there from before (a server had it open) is this one.
                string name;
                using (var file = PakFile.Open(source))
                {
                    name = $"{PlacedPrefix}{Convert.ToHexStringLower(PakFile.Read(file)!.IndexSha1)[..8]}_{index + 1}_P.pak";
                }

                var placed = Path.Combine(target, name);
                if (signed)
                {
                    WriteSignature(source, Path.ChangeExtension(placed, ".sig"));
                }

                if (!File.Exists(placed) && !CreateHardLink(placed, source, 0))
                {
                    File.Copy(source, placed);
                }

                tell($"Your paks: {pak.File} is in the game as {FolderName}\\{name}");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                tell($"Your paks: left out {pak.File} ({exception.Message})");
            }
        }
    }

    /// <summary>
    /// Deletes what <see cref="PlaceAll"/> put in <paramref name="target"/>, and the folder once it is empty: only files
    /// with the names it gives. A pak goes before its .sig, as a signed build stops on a pak without one. The caller holds the lock.
    /// </summary>
    private void TakeAway(string target)
    {
        var record = Record();
        if (!record.Contains(target, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            if (Directory.Exists(target) && !File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint))
            {
                foreach (var pak in Directory.GetFiles(target).Where(file => PlacedPak().IsMatch(Path.GetFileName(file))))
                {
                    File.Delete(pak);
                }

                foreach (var sig in Directory.GetFiles(target).Where(file => PlacedSig().IsMatch(Path.GetFileName(file))))
                {
                    File.Delete(sig);
                }

                if (!Directory.EnumerateFileSystemEntries(target).Any())
                {
                    Directory.Delete(target);
                }
            }
            else if (!Directory.Exists(Path.GetPathRoot(target)))
            {
                return; // the build's drive isn't connected: next time
            }

            SaveRecord([.. record.Where(placed => !Same(placed, target))]);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log($"Your paks: {target} couldn't be emptied yet ({exception.Message}); the launcher tries again at the next start of it, the game or a server");
        }
    }

    private void Release(string target)
    {
        lock (_gate)
        {
            if (_uses.GetValueOrDefault(target) is var uses and > 1)
            {
                _uses[target] = uses - 1;
                return;
            }

            _uses.Remove(target);
            TakeAway(target);
        }
    }

    /// <summary><see cref="Processes.ConfigPak.Signature"/>'s .sig, for a pak of any size: a zeroed master signature, the chunk count and each 64 KiB chunk's CRC32.</summary>
    private static void WriteSignature(string pak, string path)
    {
        using var file = PakFile.Open(pak);
        var sig = new byte[68 + (4 * ((file.Length + SigChunk - 1) / SigChunk))];
        BinaryPrimitives.WriteUInt32LittleEndian(sig.AsSpan(64), (uint)((sig.Length - 68) / 4));
        var chunk = new byte[SigChunk];
        for (var at = 68; at < sig.Length; at += 4)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(sig.AsSpan(at), Crc32(chunk.AsSpan(0, file.ReadAtLeast(chunk, SigChunk, throwOnEndOfStream: false))));
        }

        File.WriteAllBytes(path, sig);
    }

    private static readonly uint[] CrcTable = [.. Enumerable.Range(0, 256).Select(value =>
    {
        var crc = (uint)value;
        for (var bit = 0; bit < 8; bit++)
        {
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }

        return crc;
    })];

    /// <summary><see cref="Processes.ConfigPak.Crc32"/> by table: a player's pak can be gigabytes.</summary>
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc = CrcTable[(byte)(crc ^ b)] ^ (crc >> 8);
        }

        return ~crc;
    }

    /// <summary>The saved list; an unreadable one counts as none, so its paks show up turned off.</summary>
    private static List<UserPak> Saved(string folder)
    {
        try
        {
            return JsonSerializer.Deserialize<List<UserPak>>(File.ReadAllText(Path.Combine(folder, ListFile)))?.Where(pak => pak?.File is not null).ToList() ?? [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private static void Save(string folder, IReadOnlyList<UserPak> paks) =>
        Replace(Path.Combine(folder, ListFile), JsonSerializer.Serialize(paks, ListOptions));

    private List<string> Record()
    {
        try
        {
            return File.Exists(PlacedRecord) ? [.. File.ReadAllLines(PlacedRecord).Where(line => line.EndsWith(@"\" + FolderName, StringComparison.OrdinalIgnoreCase))] : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void SaveRecord(IReadOnlyList<string> targets)
    {
        Directory.CreateDirectory(_root);
        Replace(PlacedRecord, string.Join(Environment.NewLine, targets));
    }

    private static void Replace(string path, string text)
    {
        File.WriteAllText(path + ".tmp", text);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^pakchunkCoreUserPak-[0-9a-f]{8}_\d+_P\.pak$", RegexOptions.IgnoreCase)]
    private static partial Regex PlacedPak();

    [GeneratedRegex(@"^pakchunkCoreUserPak-[0-9a-f]{8}_\d+_P\.sig$", RegexOptions.IgnoreCase)]
    private static partial Regex PlacedSig();

    [LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateHardLink(string fileName, string existingFileName, nint securityAttributes);

    private sealed class Use(UserPaks owner, string target) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Release(target);
            }
        }
    }
}
