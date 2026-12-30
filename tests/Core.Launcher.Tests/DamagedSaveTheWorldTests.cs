using System.Buffers.Binary;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>On made-up files in temporary folders only.</summary>
public sealed class DamagedSaveTheWorldTests
{
    private const string Main = "pakchunk11-WindowsClient";
    private const string Second = "pakchunk11_s1-WindowsClient";
    private const int HeaderEnd = 6000;
    private const int ContentEnd = 9000;

    private static readonly string[] Extensions = [".pak", ".sig", ".ucas", ".utoc"];

    /// <summary>A made-up .utoc: the container's header in the first two blocks, the second compressed, a package in the third.</summary>
    private static byte[] Contents()
    {
        var toc = new byte[144 + (2 * 22) + (3 * 12)];
        "-==--==--==--==-"u8.CopyTo(toc);
        foreach (var (at, value) in new[] { (16, 2), (20, 144), (24, 2), (28, 3), (32, 12), (44, 65536), (80, 13) })
        {
            BinaryPrimitives.WriteInt32LittleEndian(toc.AsSpan(at), value);
        }

        toc[144 + 11] = 10;
        toc[144 + 12 + 11] = 2;
        BinaryPrimitives.WriteUInt32BigEndian(toc.AsSpan(144 + 24 + 6), 2 * 65536);
        foreach (var (block, offset, length) in new[] { (0, 0, 4000), (1, 4000, HeaderEnd - 4000), (2, HeaderEnd, ContentEnd - HeaderEnd) })
        {
            BinaryPrimitives.WriteUInt64LittleEndian(toc.AsSpan(144 + 44 + (12 * block)), (uint)offset | ((ulong)(uint)length << 40));
        }

        toc[144 + 44 + 12 + 11] = 1;
        return toc;
    }

    /// <summary>Content of <paramref name="length"/> bytes, the first <paramref name="blank"/> of them zero.</summary>
    private static byte[] Content(int length, int blank) => [.. Enumerable.Range(0, length).Select(at => at < blank ? (byte)0 : (byte)7)];

    private static void Put(string paks, string set, byte[] content)
    {
        Directory.CreateDirectory(paks);
        var pak = new byte[5000];
        BitConverter.TryWriteBytes(pak.AsSpan(pak.Length - 204), 0x5A6F12E1u);
        BitConverter.TryWriteBytes(pak.AsSpan(pak.Length - 200), 11);
        Write(Path.Combine(paks, set + ".pak"), pak);
        Write(Path.Combine(paks, set + ".sig"), [1]);
        Write(Path.Combine(paks, set + ".utoc"), Contents());
        Write(Path.Combine(paks, set + ".ucas"), content);
    }

    private static void Write(string path, byte[] bytes)
    {
        File.WriteAllBytes(path, bytes);
        File.SetCreationTimeUtc(path, DateTime.UtcNow.AddHours(-25));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-25));
    }

    private static BuildSettings Build(string path, int changelist = KnownBuilds.Fortnite1440) => new() { Name = "14.40", Path = path, Changelist = changelist };

    private static string[] Left(string paks) => [.. Directory.GetFiles(paks).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    private static string[] Files(params string[] sets) => [.. sets.SelectMany(set => Extensions.Select(extension => set + extension)).Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData(KnownBuilds.Fortnite1440)]
    [InlineData(KnownBuilds.Fortnite1450)]
    public void ASetThatIsBlankAtTheStartIsDeletedAndNothingElse(int changelist)
    {
        using var folder = new TempFolder();
        var paks = ServerAssets.PaksFolder(folder.Path);
        Put(paks, Main, Content(ContentEnd, HeaderEnd));
        Put(paks, Second, Content(ContentEnd, 0));
        Put(paks, "pakchunk10-WindowsClient", Content(ContentEnd, ContentEnd));
        Put(paks, "pakchunk11_s2-WindowsClient", Content(ContentEnd, ContentEnd));
        Put(Path.Combine(paks, "Backup"), Main, Content(ContentEnd, ContentEnd));

        var line = Assert.Single(DamagedSaveTheWorld.Delete(Build(folder.Path, changelist)));
        Assert.Contains($"Deleted {Main} (.pak, .sig, .utoc, .ucas)", line);
        Assert.Contains("Save the World needs a complete copy of 14.40", line);
        Assert.Equal(Files(Second, "pakchunk10-WindowsClient", "pakchunk11_s2-WindowsClient"), Left(paks));
        Assert.Equal(Files(Main), Left(Path.Combine(paks, "Backup")));
        Assert.Empty(DamagedSaveTheWorld.Delete(Build(folder.Path, changelist)));
    }

    [Fact]
    public void TheSecondSetIsJudgedByItself()
    {
        using var folder = new TempFolder();
        var paks = ServerAssets.PaksFolder(folder.Path);
        Put(paks, Main, Content(ContentEnd, 0));
        Put(paks, Second, Content(ContentEnd, ContentEnd));
        Assert.Contains($"Deleted {Second} ", Assert.Single(DamagedSaveTheWorld.Delete(Build(folder.Path))));
        Assert.Equal(Files(Main), Left(paks));
    }

    [Theory]
    [InlineData(ContentEnd, 0)] // healthy
    [InlineData(ContentEnd, HeaderEnd - 1)] // the header isn't all blank
    [InlineData(ContentEnd - 1, 0)] // cut late
    [InlineData(ContentEnd - 1, ContentEnd - 1)] // cut and blank: the game leaves a cut one out
    [InlineData(HeaderEnd - 1, 0)] // cut in the header
    [InlineData(0, 0)] // empty
    public void ASetTheGameReadsOrLeavesOutStays(int length, int blank)
    {
        using var folder = new TempFolder();
        var paks = ServerAssets.PaksFolder(folder.Path);
        Put(paks, Main, Content(length, blank));
        Assert.Empty(DamagedSaveTheWorld.Delete(Build(folder.Path)));
        Assert.Equal(Files(Main), Left(paks));
    }

    [Theory]
    [InlineData(".pak")]
    [InlineData(".utoc")]
    [InlineData(".ucas")]
    public void ASetWithAFileMissingOrUnknownStays(string extension)
    {
        using var folder = new TempFolder();
        var paks = ServerAssets.PaksFolder(folder.Path);
        Put(paks, Main, Content(ContentEnd, ContentEnd));
        var path = Path.Combine(paks, Main + extension);
        if (extension != ".ucas")
        {
            Write(path, new byte[500]);
            Assert.Empty(DamagedSaveTheWorld.Delete(Build(folder.Path)));
            Assert.Equal(4, Left(paks).Length);
        }

        File.Delete(path);
        Assert.Empty(DamagedSaveTheWorld.Delete(Build(folder.Path)));
        Assert.Equal(3, Left(paks).Length);
    }

    [Fact]
    public void NothingHappensWithoutTheFilesOrOnAnotherBuild()
    {
        using var folder = new TempFolder();
        Assert.Empty(DamagedSaveTheWorld.Delete(Build(folder.Path)));

        var paks = ServerAssets.PaksFolder(folder.Path);
        Put(paks, Main, Content(ContentEnd, ContentEnd));
        foreach (var changelist in new[] { 0, KnownBuilds.Fortnite1430, KnownBuilds.Fortnite1450 + 1 })
        {
            Assert.Empty(DamagedSaveTheWorld.Delete(Build(folder.Path, changelist)));
        }

        Assert.Equal(Files(Main), Left(paks));
    }

    [Theory]
    [InlineData(FileAccess.Read)]
    [InlineData(FileAccess.Write)]
    public void ASetInUseStays(FileAccess access)
    {
        using var folder = new TempFolder();
        var paks = ServerAssets.PaksFolder(folder.Path);
        Put(paks, Main, Content(ContentEnd, ContentEnd));
        using (new FileStream(Path.Combine(paks, Main + ".sig"), FileMode.Open, access, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.Empty(DamagedSaveTheWorld.Delete(Build(folder.Path)));
        }

        Assert.Equal(Files(Main), Left(paks));
    }

    [Fact]
    public void ASetChangedInTheLastDayStays()
    {
        using var folder = new TempFolder();
        var paks = ServerAssets.PaksFolder(folder.Path);
        Put(paks, Main, Content(ContentEnd, ContentEnd));
        File.SetLastWriteTimeUtc(Path.Combine(paks, Main + ".utoc"), DateTime.UtcNow.AddHours(-23));
        Assert.Empty(DamagedSaveTheWorld.Delete(Build(folder.Path)));
        Assert.Equal(Files(Main), Left(paks));
    }

    [Fact]
    public void ASetStaysWhileAProcessOfTheBuildRuns()
    {
        using var folder = new TempFolder();
        var paks = ServerAssets.PaksFolder(folder.Path);
        Put(paks, Main, Content(ContentEnd, ContentEnd));
        var executable = Path.Combine(folder.Path, "waits.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), executable);
        // Many times: what a process says of itself in its first moments differs from start to start.
        for (var start = 0; start < 20; ++start)
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable, "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
            try
            {
                Assert.Empty(DamagedSaveTheWorld.Delete(Build(folder.Path)));
                Assert.Equal(Files(Main), Left(paks));
            }
            finally
            {
                process.Kill();
                process.WaitForExit();
            }
        }

        Assert.Single(DamagedSaveTheWorld.Delete(Build(folder.Path)));
        Assert.Empty(Left(paks));
    }

    [Fact]
    public void ADeleteWindowsRefusesIsOnlyALine()
    {
        using var folder = new TempFolder();
        var paks = ServerAssets.PaksFolder(folder.Path);
        Put(paks, Main, Content(ContentEnd, ContentEnd));
        var pak = Path.Combine(paks, Main + ".pak");
        File.SetAttributes(pak, FileAttributes.ReadOnly);
        try
        {
            Assert.Contains("Deleted: nothing", Assert.Single(DamagedSaveTheWorld.Delete(Build(folder.Path))));
            Assert.Equal(Files(Main), Left(paks));
        }
        finally
        {
            File.SetAttributes(pak, FileAttributes.Normal);
        }
    }
}
