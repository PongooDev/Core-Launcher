using System.Buffers.Binary;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>What is said about a copy of a build that isn't whole (<see cref="BuildCheck"/>), and which build a picked folder becomes.</summary>
public sealed class BuildCheckTests
{
    private static BuildSettings Build(string folder, int changelist = KnownBuilds.Fortnite172) =>
        KnownBuilds.Create(folder, BuildVersion.Unknown with { Changelist = changelist }, false);

    private static void Exe(string root)
    {
        var path = Path.Combine(root, BuildDetector.ClientExecutable);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Program(600));
    }

    /// <summary>The start of a program with one section of 100 bytes at 500.</summary>
    internal static byte[] Program(int length)
    {
        var bytes = new byte[600];
        "MZ"u8.CopyTo(bytes);
        bytes[0x3C] = 0x80;
        "PE"u8.CopyTo(bytes.AsSpan(0x80));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x80 + 6), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x80 + 20), 16);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x80 + 24 + 16 + 16), 100);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x80 + 24 + 16 + 20), 500);
        return bytes[..length];
    }

    private static void Pak(string root, string name, bool whole = true)
    {
        var folder = Path.Combine(root, "FortniteGame", "Content", "Paks");
        Directory.CreateDirectory(folder);
        var bytes = new byte[300];
        if (whole)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(300 - 44), 0x5A6F12E1);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(300 - 40), 4);
        }

        File.WriteAllBytes(Path.Combine(folder, name), bytes);
    }

    [Fact]
    public void AWholeBuildHasNoProblemAndNeitherDoesOneWhosePaksCantBeRead()
    {
        using var folder = new TempFolder();
        Exe(folder.Path);
        Pak(folder.Path, "pakchunk0-WindowsClient.pak");
        Pak(folder.Path, "pakchunk1-WindowsClient.pak");
        Assert.Null(BuildCheck.Problem(Build(folder.Path)));

        // Core's own paks aren't the build's.
        Pak(folder.Path, "pakchunkCoreConfig-WindowsClient_P.pak", whole: false);
        Assert.Null(BuildCheck.Problem(Build(folder.Path)));

        using var newer = new TempFolder();
        Exe(newer.Path);
        Pak(newer.Path, "pakchunk0-WindowsClient.pak", whole: false);
        Assert.Null(BuildCheck.Problem(Build(newer.Path)));
    }

    /// <summary>A made-up .utoc of one chunk in two blocks, whose .ucas is <paramref name="length"/> bytes long.</summary>
    internal static byte[] Contents(int length)
    {
        var toc = new byte[144 + 22 + (2 * 12) + 50];
        "-==--==--==--==-"u8.CopyTo(toc);
        foreach (var (offset, value) in new[] { (16, 2), (20, 144), (24, 1), (28, 2), (32, 12) })
        {
            BinaryPrimitives.WriteInt32LittleEndian(toc.AsSpan(offset), value);
        }

        BinaryPrimitives.WriteUInt64LittleEndian(toc.AsSpan(144 + 22), 1000ul << 40);
        BinaryPrimitives.WriteUInt64LittleEndian(toc.AsSpan(144 + 22 + 12), 1008ul | ((ulong)(length - 1008) << 40));
        return toc;
    }

    [Fact]
    public void From1440OnEachPakNeedsItsContainer()
    {
        using var folder = new TempFolder();
        Exe(folder.Path);
        var paks = Path.Combine(folder.Path, "FortniteGame", "Content", "Paks");
        void Container(string name)
        {
            Directory.CreateDirectory(paks);
            File.WriteAllBytes(Path.Combine(paks, name + ".utoc"), Contents(3000));
            File.WriteAllBytes(Path.Combine(paks, name + ".ucas"), new byte[3008]);
        }

        Pak(folder.Path, "pakchunk0-WindowsClient.pak");
        Pak(folder.Path, "pakchunk10-WindowsClient.pak");
        Pak(folder.Path, "pakchunk11-WindowsClient.pak"); // Save the World's, never judged
        Pak(folder.Path, "pakchunkCoreConfig-WindowsClient_P.pak"); // Core's, without a container
        var build = Build(folder.Path, KnownBuilds.Fortnite1440);
        Container("pakchunk0-WindowsClient");
        Container("global");
        Assert.Contains("pakchunk10-WindowsClient.utoc in", BuildCheck.Problem(build));

        Container("pakchunk10-WindowsClient");
        Assert.Null(BuildCheck.Problem(build));

        // A player's own pak has files in it and no container.
        Pak(folder.Path, "pakchunk500-WindowsClient.pak");
        var own = Path.Combine(paks, "pakchunk500-WindowsClient.pak");
        File.WriteAllBytes(own, [.. new byte[2000], .. File.ReadAllBytes(own)]);
        Assert.Null(BuildCheck.Problem(build));

        File.WriteAllBytes(Path.Combine(paks, "pakchunk10-WindowsClient.ucas"), new byte[2999]);
        File.Delete(Path.Combine(paks, "global.ucas"));
        Assert.Contains("global.ucas, pakchunk10-WindowsClient.ucas in", BuildCheck.Problem(build));

        // A layout from a later engine isn't judged, and older builds have no containers.
        var later = Contents(3000);
        later[16] = 3;
        File.WriteAllBytes(Path.Combine(paks, "pakchunk10-WindowsClient.utoc"), later);
        Container("global");
        Assert.Null(BuildCheck.Problem(build));
        File.Delete(Path.Combine(paks, "pakchunk0-WindowsClient.utoc"));
        Assert.Null(BuildCheck.Problem(Build(folder.Path, KnownBuilds.Fortnite1430)));
    }

    [Fact]
    public void AMissingExeMissingPaksAndACutOffPakAreNamed()
    {
        using var folder = new TempFolder();
        var build = Build(folder.Path);
        Assert.Contains("FortniteClient-Win64-Shipping.exe is missing", BuildCheck.Problem(build));

        Exe(folder.Path);
        Assert.Contains("isn't complete", BuildCheck.Problem(build));

        Pak(folder.Path, "pakchunk0-WindowsClient.pak");
        Pak(folder.Path, "pakchunk5-WindowsClient.pak", whole: false);
        var problem = BuildCheck.Problem(build);
        Assert.Contains("pakchunk5-WindowsClient.pak", problem);
        Assert.Contains("is cut short", problem);
        Assert.DoesNotContain("pakchunk0", problem);

        Assert.Null(BuildCheck.Problem(Build(folder.Combine("Gone"))));
    }

    [Fact]
    public void ACutOffSaveTheWorldPakIsNoProblem()
    {
        using var folder = new TempFolder();
        Exe(folder.Path);
        Pak(folder.Path, "pakchunk0-WindowsClient.pak");
        Pak(folder.Path, "pakchunk11-WindowsClient.pak", whole: false);
        Assert.Null(BuildCheck.Problem(Build(folder.Path, KnownBuilds.Fortnite1300)));
        Assert.NotNull(BuildCheck.Problem(Build(folder.Path)));
    }

    [Fact]
    public void FilesLeftHalfByAStoppedExtractionAreNamed()
    {
        using var folder = new TempFolder();
        var build = Build(folder.Path, KnownBuilds.Fortnite1440);
        var paks = folder.Combine("FortniteGame", "Content", "Paks");
        var time = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        void File(string name, byte[] bytes)
        {
            System.IO.File.WriteAllBytes(Path.Combine(paks, name), bytes);
            // A folder is only looked at again when its files changed; the clock may be too coarse for two writes in a row.
            System.IO.File.SetLastWriteTimeUtc(Path.Combine(paks, name), time = time.AddMinutes(1));
        }

        void Set(string name)
        {
            Pak(folder.Path, name + ".pak");
            File(name + ".utoc", Contents(3000));
            File(name + ".ucas", new byte[3008]);
            File(name + ".sig", new byte[600]);
        }

        Exe(folder.Path);
        foreach (var name in new[] { "pakchunk0-WindowsClient", "pakchunk10-WindowsClient", "pakchunk10_s1-WindowsClient", "pakchunk10_s2-WindowsClient", "pakchunk10optional-WindowsClient", "global" })
        {
            Set(name);
        }

        System.IO.File.Delete(Path.Combine(paks, "global.pak"));
        System.IO.File.Delete(Path.Combine(paks, "global.sig"));
        // What Core takes away or adds itself: Save the World's damaged files, its own paks without all their parts.
        File("pakchunk11_s1-WindowsClient.utoc", []);
        File("pakchunkCoreServerAssets-WindowsClient_P.utoc", []);
        Assert.Null(BuildCheck.Problem(build));

        File("pakchunk10-WindowsClient.sig", []);
        Assert.Contains("is damaged: pakchunk10-WindowsClient.sig in", BuildCheck.Problem(build));
        File("pakchunk10-WindowsClient.sig", new byte[600]);
        Assert.Null(BuildCheck.Problem(build));

        System.IO.File.Delete(Path.Combine(paks, "pakchunk10-WindowsClient.sig"));
        System.IO.File.Delete(Path.Combine(paks, "pakchunk0-WindowsClient.pak"));
        Assert.Contains("isn't complete: pakchunk0-WindowsClient.pak, pakchunk10-WindowsClient.sig in", BuildCheck.Problem(build));
        Set("pakchunk0-WindowsClient");
        Set("pakchunk10-WindowsClient");
        foreach (var part in new[] { ".pak", ".utoc", ".ucas", ".sig" })
        {
            System.IO.File.Delete(Path.Combine(paks, "pakchunk10_s1-WindowsClient" + part));
        }

        Assert.Contains("isn't complete: pakchunk10_s1-WindowsClient.utoc in", BuildCheck.Problem(build));
        Set("pakchunk10_s1-WindowsClient");
        File("pakchunk10_s2-WindowsClient.ucas", [1, .. new byte[2 << 20]]);
        Assert.Contains("pakchunk10_s2-WindowsClient.ucas in", BuildCheck.Problem(build));
        Assert.Contains("only extracted in part. Extract the build again", BuildCheck.Problem(build));
    }

    [Fact]
    public void AnExeCutShortAndAPakWhoseIndexIsGoneAreNamed()
    {
        using var folder = new TempFolder();
        var build = Build(folder.Path);
        Exe(folder.Path);
        Pak(folder.Path, "pakchunk0-WindowsClient.pak");
        Pak(folder.Path, "pakchunk1-WindowsClient.pak");
        Assert.Null(BuildCheck.Problem(build));

        var pak = folder.Combine("FortniteGame", "Content", "Paks", "pakchunk1-WindowsClient.pak");
        var bytes = File.ReadAllBytes(pak);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(300 - 36), 5000);
        File.WriteAllBytes(pak, [0, .. bytes]);
        Assert.Contains("pakchunk1-WindowsClient.pak in", BuildCheck.Problem(build));

        foreach (var length in new[] { 0, 300, 599 })
        {
            File.WriteAllBytes(build.ExecutablePath, Program(length));
            Assert.Contains("FortniteClient-Win64-Shipping.exe is empty or cut short", BuildCheck.Problem(build));
        }
    }

    [Fact]
    public void PartsOfASplitChunkHaveNoGaps()
    {
        Assert.Empty(BuildFiles.MissingParts(["pakchunk10-W.utoc", "pakchunk10_s1-W.utoc", "pakchunk10_s1optional-W.utoc", "pakchunk10optional-W.utoc", "pakChunkEarly-W.utoc", "global.utoc", "pakchunk5-W_P.utoc"]));
        Assert.Equal(["pakchunk10-W.utoc", "pakchunk10_s2-W.utoc"], BuildFiles.MissingParts(["pakchunk10_s1-W.utoc", "pakchunk10_s3-W.utoc"]));
        Assert.Equal(["pakchunk10_s1optional-W.utoc"], BuildFiles.MissingParts(["pakchunk10optional-W.utoc", "pakchunk10_s2optional-W.utoc"]));
    }

    /// <summary>Not a check of the code alone: whole builds on this PC, named in CORE_BUILDS (path=changelist;...), have no problem. Reads only.</summary>
    [Fact]
    public void GoodBuildsHaveNoProblem()
    {
        var builds = Environment.GetEnvironmentVariable("CORE_BUILDS");
        Assert.SkipWhen(string.IsNullOrEmpty(builds), "CORE_BUILDS isn't set");
        foreach (var parts in builds!.Split(';').Select(build => build.Split('=')))
        {
            var build = Build(parts[0], int.Parse(parts[1]));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var problem = BuildCheck.Problem(build);
            var first = clock.ElapsedMilliseconds;
            clock.Restart();
            _ = BuildCheck.Problem(build);
            TestContext.Current.SendDiagnosticMessage($"{parts[0]}: {problem ?? "fine"}, {first} ms, again {clock.ElapsedMilliseconds} ms");
            Assert.Null(problem);
        }
    }

    [Fact]
    public void AnotherCopyOfTheSameVersionIsTheOneUsed()
    {
        using var folder = new TempFolder();
        var version = BuildVersion.Unknown with { Changelist = KnownBuilds.Fortnite172 };
        var (first, second, third) = (folder.Combine("First"), folder.Combine("Second"), folder.Combine("Third"));
        Exe(first);
        Exe(second);
        Exe(third);
        var settings = new LauncherSettings();
        var build = KnownBuilds.Use(settings, new DetectedBuild(first, version, "test"));

        // Picked before: the same entry.
        Assert.Same(build, KnownBuilds.Use(settings, new DetectedBuild(first, version, "test")));

        // The first is still there, so the second gets an entry and name of its own, and is selected.
        var other = KnownBuilds.Use(settings, new DetectedBuild(second, version, "test"));
        Assert.Equal((second, $"{build.Name} (2)"), (other.Path, other.Name));
        Assert.Same(other, settings.FindSelectedBuild());

        // The first copy is gone: its entry, with the player's options, moves to the new folder.
        Directory.Delete(first, true);
        Assert.Same(build, KnownBuilds.Use(settings, new DetectedBuild(third, version, "test")));
        Assert.Equal(third, build.Path);
        Assert.Equal(2, settings.Builds.Count);
        Assert.Same(build, settings.FindSelectedBuild());
    }
}
