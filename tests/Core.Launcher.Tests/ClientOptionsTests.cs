using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

public sealed class ClientOptionsTests
{
    private static BuildSettings Build(params DllRole[] clientDlls) =>
        new() { Name = "Test", Path = @"C:\Test", ClientDlls = [.. clientDlls], ServerDlls = [DllRole.Server, DllRole.Redirect] };

    private static string Client(LauncherSettings settings, BuildSettings build) =>
        LaunchArguments.Client(build, BackendEndpoint.Local(5700), "Player", null, ClientOptions.Switches(settings, build));

    [Fact]
    public void BothAreOffByDefaultAndSaveOnTheirOwn()
    {
        using var folder = new TempFolder();
        var store = new SettingsStore(folder.Combine("settings.json"));
        Assert.False(store.Load().EditOnRelease);
        Assert.False(store.Load().ResetOnRelease);

        store.Save(new LauncherSettings { EditOnRelease = true });
        Assert.True(store.Load().EditOnRelease);
        Assert.False(store.Load().ResetOnRelease);

        store.Save(new LauncherSettings { ResetOnRelease = true });
        Assert.False(store.Load().EditOnRelease);
        Assert.True(SettingsStore.Clone(store.Load()).ResetOnRelease);
    }

    [Fact]
    public void WithBothOffTheCommandLineIsUnchanged()
    {
        var build = Build(DllRole.Client, DllRole.Redirect);
        Assert.Equal(LaunchArguments.Client(build, BackendEndpoint.Local(5700), "Player"), Client(new LauncherSettings(), build));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void EachOptionAddsItsOwnSwitch(bool edit, bool reset)
    {
        var arguments = Client(new LauncherSettings { EditOnRelease = edit, ResetOnRelease = reset }, Build(DllRole.Client, DllRole.Redirect)).Split(' ');
        Assert.Equal(edit, arguments.Contains("-CoreEditOnRelease"));
        Assert.Equal(reset, arguments.Contains("-CoreResetOnRelease"));
    }

    [Fact]
    public void OnlyAClientWithCoreClientGetsThem()
    {
        var settings = new LauncherSettings { EditOnRelease = true, ResetOnRelease = true };
        Assert.DoesNotContain("OnRelease", Client(settings, Build(DllRole.Redirect)));
        Assert.DoesNotContain("OnRelease", LaunchArguments.Server(Build(DllRole.Client), 5700, "CoreServer1"));
    }
}
