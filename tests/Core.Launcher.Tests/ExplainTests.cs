using System.ComponentModel;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Native;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>What the launcher says on a PC that isn't as it should be: no internet, a full drive, an antivirus, a locked folder.</summary>
public sealed class ExplainTests
{
    [Fact]
    public void WhySaysWhatToDo()
    {
        Assert.Contains("Check this PC's internet", Explain.Why(new HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known. (api.github.com:443)")));
        Assert.Contains("try again in an hour", Explain.Why(new HttpRequestException("rate limit exceeded", null, HttpStatusCode.Forbidden)));
        Assert.Contains("date and time", Explain.Why(new HttpRequestException(HttpRequestError.SecureConnectionError, "The SSL connection could not be established")));
        Assert.Contains("the drive is full", Explain.Why(new IOException("There is not enough space on the disk.", unchecked((int)0x80070070))));
        Assert.Contains("Controlled folder access", Explain.Why(new UnauthorizedAccessException("Access to the path is denied.")));
        Assert.Contains("an antivirus blocked it", Explain.Why(new Win32Exception(225, "virus")));
        Assert.Equal("api.github.com didn't answer within 30 s", Explain.Why(new HttpRequestException("api.github.com didn't answer within 30 s")));
    }

    [Fact]
    public void AGameWindowsRefusesToStartSaysWhy()
    {
        const string game = @"C:\Builds\14.20\FortniteClient-Win64-Shipping.exe";
        Assert.Contains("antivirus", Explain.StartFailure(225, game));
        Assert.Contains("administrator", Explain.StartFailure(740, game));
        Assert.Contains("memory", Explain.StartFailure(1455, game));
        Assert.Contains("(error 193)", Explain.StartFailure(193, game));

        using var folder = new TempFolder();
        var broken = folder.Combine("Game.exe");
        File.WriteAllText(broken, "not a program");
        using var job = new JobObject();
        var failure = Assert.Throws<Win32Exception>(() => GameProcess.Start(new GameLaunch(broken, "", [], false), job));
        Assert.Contains("Windows couldn't start", failure.Message);
        Assert.Contains($"(error {failure.NativeErrorCode})", failure.Message);
    }

    [Fact]
    public void AGameThatCrashesAsItStartsIsToldAndOneThatWasClosedIsNot()
    {
        var build = new BuildSettings { Name = "14.20", Path = @"C:\gone" };
        Assert.Contains("14.20 closed by itself 5 s after it started (0xC0000005)", LauncherHost.EarlyExitMessage(build, TimeSpan.FromSeconds(5), 0xC0000005));
        Assert.Null(LauncherHost.EarlyExitMessage(build, TimeSpan.FromSeconds(5), 0));
        Assert.Null(LauncherHost.EarlyExitMessage(build, TimeSpan.FromSeconds(5), 1));
        Assert.Null(LauncherHost.EarlyExitMessage(build, TimeSpan.FromMinutes(20), 0xC0000005));
    }

    [Fact]
    public void AnUpdateWindowsWontStartIsTakenBack()
    {
        using var folder = new TempFolder();
        var (running, downloaded) = (folder.Combine("CoreLauncher.exe"), folder.Combine("CoreLauncher.exe.new"));
        File.WriteAllText(running, "old");
        File.WriteAllText(downloaded, "new");
        LauncherUpdater.Swap(running, downloaded);
        Assert.Equal("new", File.ReadAllText(running));
        LauncherUpdater.Undo(running);
        Assert.Equal("old", File.ReadAllText(running));
        LauncherUpdater.Undo(running);
        Assert.Equal("old", File.ReadAllText(running));
    }

    [Fact]
    public void AStartThatFailsNamesTheFolderAndTheReason()
    {
        var text = App.StartFailure(new IOException("There is not enough space on the disk.", unchecked((int)0x80070070)), LauncherPaths.Default.Root);
        Assert.Contains("can't use its folder", text);
        Assert.Contains("the drive is full", text);
    }

    [Fact]
    public void ABuildFolderCoreCantWriteItsLogIntoIsNamedAndNothingIsLeftInOneItCan()
    {
        using var folder = new TempFolder();
        Assert.Null(CoreLogFiles.WriteProblem(folder.Path));
        Assert.Empty(Directory.GetFiles(folder.Path));

        var locked = new DirectoryInfo(folder.Combine("Locked"));
        locked.Create();
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, AccessControlType.Deny);
        var access = locked.GetAccessControl();
        access.AddAccessRule(rule);
        locked.SetAccessControl(access);
        try
        {
            var problem = CoreLogFiles.WriteProblem(locked.FullName);
            Assert.NotNull(problem);
            Assert.Contains(locked.FullName, problem);
            Assert.Contains("Move the build to a folder of your own", problem);
        }
        finally
        {
            access.RemoveAccessRule(rule);
            locked.SetAccessControl(access);
        }
    }
}
