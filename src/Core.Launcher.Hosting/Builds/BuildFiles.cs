using System.Text;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Paks;

namespace Core.Launcher.Hosting.Builds;

/// <summary>
/// The parts of <see cref="BuildCheck"/> that look at a build's files by name and size, and read a few KB of a file at most:
/// a build is 30 to 100 GB.
/// </summary>
internal static class BuildFiles
{
    /// <summary>What an unpacker that sets a file's size first leaves at its end when it is stopped. No good container ends in this many.</summary>
    private const int Blank = 16 * 1024;

    /// <summary>The pakchunk's signature has a CRC of 4 bytes for each block of the pak of this size (FPakInfo::MaxChunkDataSize).</summary>
    private const int SignedBlock = 64 * 1024;

    /// <summary>Everything a check's answer depends on, without opening a file: as long as it is the same, so is the answer.</summary>
    public static string Stamp(string executable, string paks)
    {
        var text = new StringBuilder();
        foreach (var file in new DirectoryInfo(Path.GetDirectoryName(executable)!).EnumerateFiles()
            .Where(file => file.Extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) || file.Name.Equals(Path.GetFileName(executable), StringComparison.OrdinalIgnoreCase))
            .Concat(Directory.Exists(paks) ? new DirectoryInfo(paks).EnumerateFiles("*", SearchOption.AllDirectories) : []))
        {
            text.Append(file.FullName).Append('|').Append(file.Length).Append('|').Append(file.LastWriteTimeUtc.Ticks).Append('|').Append((int)file.Attributes).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Whether the exe is empty, or ends before the parts its own header lists.</summary>
    public static bool IsExecutableCut(string executable)
    {
        using var file = Open(executable);
        return PeImage.SizeOnDisk(file) is not { } size || file.Length < size;
    }

    /// <summary>The signatures that are missing or too short for their pak, and the paks missing beside a container.</summary>
    /// <param name="files">All files of the paks folder but Core's.</param>
    public static IEnumerable<string> MissingPartners(IReadOnlyList<FileInfo> files)
    {
        var known = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            known[file.FullName] = file;
        }

        var signed = files.Any(file => file.Name.StartsWith("pakchunk0", StringComparison.OrdinalIgnoreCase) && file.Extension.Equals(".sig", StringComparison.OrdinalIgnoreCase));
        foreach (var container in files.Where(file => file.Extension.Equals(".utoc", StringComparison.OrdinalIgnoreCase) && !file.Name.Equals("global.utoc", StringComparison.OrdinalIgnoreCase)))
        {
            if (!known.TryGetValue(Path.ChangeExtension(container.FullName, ".pak"), out var pak))
            {
                yield return Path.ChangeExtension(container.Name, ".pak");
            }
            else if (signed && (!known.TryGetValue(Path.ChangeExtension(container.FullName, ".sig"), out var signature)
                || signature.Length < 4 * ((pak.Length + SignedBlock - 1) / SignedBlock)))
            {
                yield return Path.ChangeExtension(container.Name, ".sig");
            }
        }
    }

    /// <summary>The first parts missing from a chunk that was split when the build was packed: _s1, _s2 and so on, without gaps.</summary>
    public static IEnumerable<string> MissingParts(IEnumerable<string> paks)
    {
        var chunks = new Dictionary<string, SortedSet<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in paks)
        {
            var dash = name.IndexOf('-');
            var part = dash < 0 ? -1 : name.IndexOf("_s", 0, dash, StringComparison.OrdinalIgnoreCase);
            var digits = part < 0 ? 0 : name[(part + 2)..dash].TakeWhile(char.IsAsciiDigit).Count();
            if (dash < 0 || part >= 0 && digits is 0 or > 4)
            {
                continue;
            }

            // "pakchunk10_s2optional-WindowsClient.pak" is part 2 of "pakchunk10{0}optional-WindowsClient.pak".
            var (chunk, number) = part < 0 ? (Optional(name), 0) : (name[..part] + "{0}" + name[(part + 2 + digits)..], int.Parse(name.AsSpan(part + 2, digits)));
            (chunks.TryGetValue(chunk, out var numbers) ? numbers : chunks[chunk] = []).Add(number);
        }

        return chunks.SelectMany(chunk => Enumerable.Range(0, chunk.Value.Max).Where(number => !chunk.Value.Contains(number))
            .Select(number => chunk.Key.Replace("{0}", number == 0 ? "" : $"_s{number}")));

        static string Optional(string name)
        {
            var end = name.IndexOf('-');
            var optional = name[..end].EndsWith("optional", StringComparison.OrdinalIgnoreCase) ? "optional".Length : 0;
            return name.Insert(end - optional, "{0}");
        }
    }

    /// <summary>Whether the pak's own footer points past its end.</summary>
    public static bool IndexIsOutside(string pak)
    {
        using var file = Open(pak);
        return PakFile.Read(file) is { } footer && (footer.IndexOffset < 0 || footer.IndexSize < 0 || footer.IndexOffset + footer.IndexSize > file.Length - footer.FooterSize);
    }

    public static bool EndsBlank(FileInfo container)
    {
        if (container.Length < 1024 * 1024)
        {
            return false;
        }

        using var file = Open(container.FullName);
        file.Seek(-Blank, SeekOrigin.End);
        var end = new byte[Blank];
        file.ReadExactly(end);
        return !end.AsSpan().ContainsAnyExcept((byte)0);
    }

    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
}
