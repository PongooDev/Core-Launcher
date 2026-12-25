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
}
