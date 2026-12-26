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
        File.WriteAllText(path, "");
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
