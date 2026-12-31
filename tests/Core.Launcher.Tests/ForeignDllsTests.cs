using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Another project's DLL beside the game's exe (<see cref="ForeignDlls"/>).</summary>
public sealed class ForeignDllsTests
{
    private static BuildSettings Build(TempFolder folder)
    {
        var build = KnownBuilds.Create(folder.Path, BuildVersion.Unknown with { Changelist = KnownBuilds.Fortnite1530 }, false);
        Directory.CreateDirectory(Path.GetDirectoryName(build.ExecutablePath)!);
        return build;
    }

    private static string Beside(BuildSettings build, string name) => Path.Combine(Path.GetDirectoryName(build.ExecutablePath)!, name);

    [Fact]
    public void NamesTheOnesNobodySigned()
    {
        using var folder = new TempFolder();
        var build = Build(folder);
        Assert.Null(ForeignDlls.Problem(build));

        File.WriteAllText(Beside(build, "xapofx1_5.dll"), "not Microsoft's");
        Assert.Contains("xapofx1_5.dll in ", ForeignDlls.Problem(build));
        Assert.Contains("isn't the game's own", ForeignDlls.Problem(build));

        File.WriteAllText(Beside(build, "version.dll"), "not Windows' own");
        Assert.Equal(["version.dll", "xapofx1_5.dll"], ForeignDlls.Find(build));
        Assert.Contains("aren't the game's own", ForeignDlls.Problem(build));
    }

    [Fact]
    public void LeavesMicrosoftsWindowsOwnAndOtherNamesAlone()
    {
        using var folder = new TempFolder();
        var build = Build(folder);
        File.Copy(typeof(object).Assembly.Location, Beside(build, "dbghelp.dll")); // Microsoft's signature in the file
        File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), Beside(build, "version.dll"));
        File.WriteAllText(Beside(build, "tbb.dll"), "a name only the game knows");
        Assert.Empty(ForeignDlls.Find(build));
    }

    [Fact]
    public void AFolderThatIsntThereOrAFileInUseSaysNothing()
    {
        using var folder = new TempFolder();
        var build = Build(folder);
        using (var held = new FileStream(Beside(build, "dxgi.dll"), FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.Null(ForeignDlls.Problem(build));
        }

        Directory.Delete(Path.GetDirectoryName(build.ExecutablePath)!, recursive: true);
        Assert.Null(ForeignDlls.Problem(build));
    }
}
