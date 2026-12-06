using System.Windows;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>The launcher opens at the size it was last closed at.</summary>
public sealed class WindowSizeTests
{
    [Fact]
    public void TheSizeItClosedAtIsUsedTheNextTime()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var host = new LauncherHost(paths);

        host.SaveWindowSize(1280, 760);

        Assert.Equal(1280, host.Settings.WindowWidth);
        Assert.Equal(760, host.Settings.WindowHeight);
        var reloaded = new SettingsStore(paths.Settings).Load();
        Assert.Equal(1280, reloaded.WindowWidth);
        Assert.Equal(760, reloaded.WindowHeight);
    }

    [Fact]
    public void AMaximizedWindowIsRememberedAndItsRestoreSizeToo()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var host = new LauncherHost(paths);

        host.SaveWindowSize(1280, 760, maximized: true);

        var reloaded = new SettingsStore(paths.Settings).Load();
        Assert.True(reloaded.WindowMaximized);
        Assert.Equal(1280, reloaded.WindowWidth);
        Assert.Equal(760, reloaded.WindowHeight);

        // Un-maximizing with the same restore size is still a change, and must be written.
        host.SaveWindowSize(1280, 760, maximized: false);

        Assert.False(new SettingsStore(paths.Settings).Load().WindowMaximized);
    }

    [Fact]
    public void ClosingRemembersTheRestoreSizeAndWhetherItWasMaximized()
    {
        var restore = new Rect(0, 0, 1280, 760);

        Assert.Equal((1100d, 720d, false), MainWindow.WindowCloseState(WindowState.Normal, restore, 1100, 720, false));
        Assert.Equal((1280d, 760d, true), MainWindow.WindowCloseState(WindowState.Maximized, restore, 1920, 1080, true));

        // Minimized from maximized keeps the maximized state; minimized from normal doesn't gain it.
        Assert.Equal((1280d, 760d, true), MainWindow.WindowCloseState(WindowState.Minimized, restore, 300, 200, true));
        Assert.Equal((1280d, 760d, false), MainWindow.WindowCloseState(WindowState.Minimized, restore, 300, 200, false));
    }

    // A window that was never shown (or one under the minimum) leaves the default alone.
    [Fact]
    public void AnUnknownSizeIsNotSaved()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var host = new LauncherHost(paths);

        host.SaveWindowSize(0, 0);

        Assert.False(File.Exists(paths.Settings));
    }

    // The size is saved on its own, so closing the launcher doesn't apply every setting again (which restarts the backend).
    [Fact]
    public void SavingTheSizeKeepsTheOtherSettingsAsTheyWere()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var host = new LauncherHost(paths);
        var updated = SettingsStore.Clone(host.Settings);
        updated.PlayerName = "MrPodge6";
        updated.Servers.Enabled = true;
        host.SaveSettings(updated);

        host.SaveWindowSize(1500, 900);

        var reloaded = new SettingsStore(paths.Settings).Load();
        Assert.Equal(1500, reloaded.WindowWidth);
        Assert.Equal(900, reloaded.WindowHeight);
        Assert.Equal("MrPodge6", reloaded.PlayerName);
        Assert.True(reloaded.Servers.Enabled);
    }
}
