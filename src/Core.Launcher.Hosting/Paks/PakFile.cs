using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Core.Launcher.Hosting.Paks;

/// <summary>
/// What a .pak's footer and index say (<see cref="Read"/>), and why a build can't use it (<see cref="Problem"/>).
/// <para>
/// The engine stops the game on a pak it can't read (FPakFile::Initialize: a wrong magic, a version above its own or a
/// file that is too short are fatal errors), so a player's file is checked before a build ever sees it. The footer
/// (FPakInfo) is the file's end: key GUID (7+), encrypted-index flag (4+), magic, version, index offset, size and SHA-1,
/// frozen flag (9 only), and the compression methods' names, four in 4.22's version 8 and five from 4.23 on.
/// </para>
/// </summary>
public sealed record PakFile(int Version, int FooterSize, bool EncryptedIndex, bool FrozenIndex, long IndexOffset, long IndexSize, byte[] IndexSha1, IReadOnlyList<string> Compression)
{
    private const uint Magic = 0x5A6F12E1;

    private const int MethodName = 32;

    /// <summary>4.22's version 8, with four compression names. Only that engine reads it, and it reads no other version 8.</summary>
    private const int FourMethodFooter = 189;

    /// <summary>More than any real index; a bigger one is a damaged footer.</summary>
    private const long MaxIndex = 512L * 1024 * 1024;

    /// <summary>Footer size, the magic's distance from the end, and the versions written that way.</summary>
    private static readonly (int Size, int MagicFromEnd, int First, int Last)[] Footers =
    [
        (44, 44, 1, 3),
        (45, 44, 4, 6),
        (61, 44, 7, 7),
        (FourMethodFooter, 44 + (4 * MethodName), 8, 8),
        (221, 44 + (5 * MethodName), 8, 8),
        (222, 45 + (5 * MethodName), 9, 9),
        (221, 44 + (5 * MethodName), 10, 11),
    ];

    /// <summary>The footer, or null when the file doesn't end in one: not a pak, or cut off.</summary>
    public static PakFile? Read(Stream file)
    {
        foreach (var (size, magicFromEnd, first, last) in Footers)
        {
            if (file.Length < size)
            {
                continue;
            }

            var footer = new byte[size];
            file.Seek(-size, SeekOrigin.End);
            file.ReadExactly(footer);
            var info = footer.AsSpan(size - magicFromEnd);
            var version = BinaryPrimitives.ReadInt32LittleEndian(info[4..]);
            if (BinaryPrimitives.ReadUInt32LittleEndian(info) != Magic || version < first || version > last)
            {
                continue;
            }

            var names = info[(version == 9 ? 45 : 44)..];
            var compression = new List<string>();
            for (; names.Length >= MethodName; names = names[MethodName..])
            {
                var name = Encoding.ASCII.GetString(names[..MethodName]).TrimEnd('\0');
                if (name.Length > 0)
                {
                    compression.Add(name);
                }
            }

            return new PakFile(version, size, version >= 4 && footer[size - magicFromEnd - 1] != 0, version == 9 && info[44] != 0,
                BinaryPrimitives.ReadInt64LittleEndian(info[8..]), BinaryPrimitives.ReadInt64LittleEndian(info[16..]), info[24..44].ToArray(), compression);
        }

        return null;
    }

    /// <summary>
    /// The footer of one of the build's own paks, which shows the newest version its engine reads (a build's paks are
    /// written by its own engine); null when it has none that can be read.
    /// </summary>
    public static PakFile? OfBuild(string paksFolder)
    {
        if (!Directory.Exists(paksFolder))
        {
            return null;
        }

        foreach (var path in Directory.EnumerateFiles(paksFolder, "*.pak")
            .Where(path => !Path.GetFileName(path).StartsWith(Components.ServerAssets.CorePakPrefix, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                using var file = Open(path);
                if (Read(file) is { } pak)
                {
                    return pak;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        return null;
    }

    /// <summary>
    /// Why the file at <paramref name="path"/> can't be used on a build whose own paks look like <paramref name="build"/>
    /// (null leaves the version unchecked), as a sentence for the player; null when it can. Reads the file, never changes it.
    /// </summary>
    public static string? Problem(string path, PakFile? build)
    {
        var name = Path.GetFileName(path);
        if (!name.EndsWith(".pak", StringComparison.OrdinalIgnoreCase))
        {
            return $"{name} isn't a .pak file. If it came in a zip, unpack it first.";
        }

        using var file = Open(path);
        if (Read(file) is not { } pak)
        {
            return $"{name} isn't a pak file Fortnite can read, or it is cut off: the end every pak has is missing. Try downloading or copying it again.";
        }

        if (build is not null && pak.TooNewFor(build))
        {
            return $"{name} was made for another game version (pak version {pak.Version}; this one reads up to {build.Version}).";
        }

        if (pak.EncryptedIndex)
        {
            return $"{name} is encrypted, and the game doesn't have its key. Ask its maker for one that isn't encrypted.";
        }

        if (pak.FrozenIndex)
        {
            return $"{name} has a frozen index, which only the game it was made for can read.";
        }

        if (build is not null && pak.Compression.FirstOrDefault(method => method is not ("Zlib" or "Gzip") && !build.Compression.Contains(method, StringComparer.OrdinalIgnoreCase)) is { } unknown)
        {
            return $"{name} is compressed with {unknown}, which this game version can't read.";
        }

        var damaged = $"{name} is damaged or cut off: its list of files doesn't match. Try downloading or copying it again.";
        if (pak.IndexOffset < 0 || pak.IndexSize is <= 0 or > MaxIndex || pak.IndexOffset > file.Length - pak.FooterSize - pak.IndexSize)
        {
            return damaged;
        }

        var index = new byte[pak.IndexSize];
        file.Seek(pak.IndexOffset, SeekOrigin.Begin);
        file.ReadExactly(index);
        if (!SHA1.HashData(index).AsSpan().SequenceEqual(pak.IndexSha1))
        {
            return damaged;
        }

        return pak.Files(index) switch
        {
            { Count: 0 } => $"{name} has no files in it.",
            { Encrypted: true } => $"{name} has encrypted files in it, and the game doesn't have their key. Ask its maker for one that isn't encrypted.",
            { End: var end } when end > pak.IndexOffset => damaged,
            _ => null,
        };
    }

    /// <summary>Lets others read it meanwhile, as the game has it open while it runs.</summary>
    public static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>The engine reads its own version and older ones, but 4.22's version 8 is read by that engine alone.</summary>
    private bool TooNewFor(PakFile build) =>
        Version > build.Version || (Version == 8 && (FooterSize == FourMethodFooter) != (build.FooterSize == FourMethodFooter));

    /// <summary>
    /// How many files the index lists, whether any is encrypted, and where the last one's data ends. The hash already
    /// shows the index is whole, so an entry this can't follow stops the reading instead of refusing the pak.
    /// </summary>
    private (int Count, bool Encrypted, long End) Files(byte[] index)
    {
        var count = -1;
        var encrypted = false;
        long end = 0;
        try
        {
            using var reader = new BinaryReader(new MemoryStream(index));
            SkipString(reader);
            count = reader.ReadInt32();
            if (Version >= 10)
            {
                // The path hash seed, then where the path hash and full directory indexes are (offset, size, SHA-1). The
                // entries follow, packed (FPakFile::DecodePakEntry); their flags' bit 22 is the encrypted one, but only
                // the first can be found without decoding them all.
                reader.ReadInt64();
                for (var part = 0; part < 2; part++)
                {
                    if (reader.ReadInt32() != 0)
                    {
                        reader.BaseStream.Seek(36, SeekOrigin.Current);
                    }
                }

                if (reader.ReadInt32() >= 4)
                {
                    encrypted = (reader.ReadUInt32() & (1u << 22)) != 0;
                }

                return (count, encrypted, end);
            }

            for (var file = 0; file < count; file++)
            {
                SkipString(reader);
                var offset = reader.ReadInt64();
                var size = reader.ReadInt64();
                reader.ReadInt64(); // uncompressed size
                var method = Version == 8 && FooterSize == FourMethodFooter ? reader.ReadByte() : reader.ReadInt32();
                if (Version == 1)
                {
                    reader.ReadInt64(); // timestamp
                }

                reader.BaseStream.Seek(20, SeekOrigin.Current); // SHA-1
                if (Version >= 3)
                {
                    if (method != 0)
                    {
                        reader.BaseStream.Seek(16L * reader.ReadInt32(), SeekOrigin.Current);
                    }

                    var flags = reader.ReadByte();
                    reader.ReadInt32(); // compression block size
                    if ((flags & 2) != 0)
                    {
                        continue; // a deleted file's record: no data
                    }

                    encrypted |= (flags & 1) != 0;
                }

                end = Math.Max(end, checked(offset + size));
            }
        }
        // ArgumentException: MemoryStream's own for a place past 2 GB.
        catch (Exception exception) when (exception is IOException or OverflowException or ArgumentException)
        {
        }

        return (count, encrypted, end);
    }

    /// <summary>An FString: a positive length counts bytes, a negative one UTF-16 characters.</summary>
    private static void SkipString(BinaryReader reader)
    {
        var length = reader.ReadInt32();
        reader.BaseStream.Seek(length >= 0 ? length : -2L * length, SeekOrigin.Current);
    }
}
