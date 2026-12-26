using System.Buffers.Binary;

namespace Core.Launcher.Hosting.Builds;

/// <summary>
/// The IoStore containers Fortnite's packages are in from 14.40 on: beside each pak, which holds the other files or none,
/// a .utoc (the table of contents) and a .ucas (the content). UE 4.26's FIoStoreTocHeader, version 2.
/// </summary>
internal static class IoStore
{
    private const int HeaderSize = 144;
    private const int Version = 2;
    private const int ChunkIdAndOffsetSize = 12 + 10;
    private const int BlockSize = 12;

    private static ReadOnlySpan<byte> Magic => "-==--==--==--==-"u8;

    /// <summary>
    /// The file of the pak's container that is missing or cut short, or null when both are whole. The contents name the
    /// place and size of every block, in order, so the last one tells how long the .ucas is at least. A .utoc of a layout
    /// this launcher doesn't know, or a file that can't be read, counts as whole.
    /// </summary>
    public static string? Problem(string pak)
    {
        var (toc, content) = (Path.ChangeExtension(pak, ".utoc"), Path.ChangeExtension(pak, ".ucas"));
        if (!File.Exists(toc))
        {
            return Path.GetFileName(toc);
        }

        if (!File.Exists(content))
        {
            return Path.GetFileName(content);
        }

        try
        {
            using var file = new FileStream(toc, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> header = stackalloc byte[HeaderSize];
            if (file.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false) < HeaderSize)
            {
                return Path.GetFileName(toc);
            }

            uint Field(ReadOnlySpan<byte> from, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(from[offset..]);
            var (entries, blocks) = (Field(header, 24), Field(header, 28));
            if (!header.StartsWith(Magic) || Field(header, 16) != Version || Field(header, 20) != HeaderSize || Field(header, 32) != BlockSize || blocks == 0)
            {
                return null;
            }

            var end = HeaderSize + (entries * (long)ChunkIdAndOffsetSize) + (blocks * (long)BlockSize);
            if (file.Length < end)
            {
                return Path.GetFileName(toc);
            }

            // FIoStoreTocCompressedBlockEntry: 5 bytes of offset, 3 of compressed size, 3 of size, the method.
            Span<byte> block = stackalloc byte[BlockSize];
            file.Seek(end - BlockSize, SeekOrigin.Begin);
            file.ReadExactly(block);
            var entry = BinaryPrimitives.ReadUInt64LittleEndian(block);
            var length = (long)(entry & 0xFF_FFFF_FFFF) + (long)(entry >> 40);
            return new FileInfo(content).Length < length ? Path.GetFileName(content) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the game opens this container and then can't read its header, the first chunk (EIoChunkType::ContainerHeader,
    /// 10): every block lies within the .ucas, and the header's bytes are all zero although a block of it is compressed.
    /// False for anything else, a layout this launcher doesn't know included.
    /// </summary>
    public static bool HasBlankHeader(Stream toc, Stream content)
    {
        const int Encrypted = 2;
        const int LongestContents = 64 << 20;
        const int LongestHeader = 16 << 20;

        // A sound container ends here: the contents are up to 10 MB.
        var start = new byte[4096];
        var read = content.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        if (read == 0 || start.AsSpan(0, read).ContainsAnyExcept((byte)0) || toc.Length is < HeaderSize or > LongestContents)
        {
            return false;
        }

        var table = new byte[toc.Length];
        toc.ReadExactly(table);
        long Field(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(offset));
        var (entries, blocks, blockLength) = (Field(24), Field(28), Field(44));
        var firstBlock = HeaderSize + (entries * ChunkIdAndOffsetSize);
        if (!table.AsSpan().StartsWith(Magic) || Field(16) != Version || Field(20) != HeaderSize || Field(32) != BlockSize || (table[80] & Encrypted) != 0
            || entries == 0 || blocks == 0 || blockLength == 0 || firstBlock + (blocks * BlockSize) > table.Length || table[HeaderSize + 11] != 10)
        {
            return false;
        }

        // FIoOffsetAndLength: 5 bytes of each, big-endian, both counted before compression.
        long Big(long at) => ((long)table[at] << 32) | BinaryPrimitives.ReadUInt32BigEndian(table.AsSpan((int)at + 1));
        var place = HeaderSize + (entries * 12);
        var (offset, length) = (Big(place), Big(place + 5));
        var last = (length - 1) / blockLength;
        if (offset != 0 || length == 0 || last >= blocks)
        {
            return false;
        }

        var (headerEnd, compressed) = (0L, false);
        for (var block = 0L; block < blocks; block++)
        {
            var at = (int)(firstBlock + (block * BlockSize));
            var entry = BinaryPrimitives.ReadUInt64LittleEndian(table.AsSpan(at));
            var end = (long)(entry & 0xFF_FFFF_FFFF) + (long)(entry >> 40);
            if (end > content.Length)
            {
                return false;
            }

            if (block <= last)
            {
                headerEnd = Math.Max(headerEnd, end);
                compressed |= table[at + 11] != 0;
            }
        }

        if (!compressed || headerEnd > LongestHeader)
        {
            return false;
        }

        var header = new byte[headerEnd];
        content.Seek(0, SeekOrigin.Begin);
        content.ReadExactly(header);
        return !header.AsSpan().ContainsAnyExcept((byte)0);
    }
}
