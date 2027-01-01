using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>
/// The Zero Crisis Finale's own server: the 16.x builds alone play Playlist_Yogurt, on Apollo_Terrain_Yogurt, so with its switch on the
/// launcher runs one more Battle Royale server with -CoreMap beside the ordinary ones.
/// </summary>
public sealed class ZeroCrisisFinaleServerTests
{
    private static LauncherSettings Settings(bool hostFinale, string name, int changelist)
    {
        var settings = new LauncherSettings { SelectedBuild = name };
        settings.Builds.Add(new() { Name = name, Changelist = changelist, ServerArguments = "-epicapp=Fortnite -nullrhi", ServerDlls = [DllRole.Redirect, DllRole.Server] });
        settings.Servers.Instances = 0;
        settings.Servers.BattleRoyaleInstances = 1;
        settings.Servers.HostTheCombine = false;
        settings.Servers.HostCreative = false;
        settings.Servers.HostZeroCrisisFinale = hostFinale;
        return settings;
    }

    [Fact]
    public void EverySixteenHasItAloneAndItIsOnByDefault()
    {
        foreach (var changelist in KnownBuilds.Changelists)
        {
            Assert.Equal(KnownBuilds.VersionOf(changelist)!.StartsWith("16.", StringComparison.Ordinal),
                KnownBuilds.PlaylistServersOf(changelist).Contains(KnownBuilds.ZeroCrisisFinale));
        }
        Assert.Contains(KnownBuilds.ZeroCrisisFinale, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1620));
        Assert.True(new ServerSettings().HostZeroCrisisFinale);
    }

    [Fact]
    public void ItRunsBesideTheBattleRoyaleServer()
    {
        var on = Settings(true, "16.00", KnownBuilds.Fortnite1600);
        Assert.Equal([new ServerAssignment("16.00", true), new ServerAssignment("16.00", true, KnownBuilds.ZeroCrisisFinale)], ServerPlan.For(on));
        Assert.Equal(2, KnownBuilds.ServerCount(on.Servers, on.FindSelectedBuild()));

        var off = Settings(false, "16.00", KnownBuilds.Fortnite1600);
        Assert.Equal([new ServerAssignment("16.00", true)], ServerPlan.For(off));

        var older = Settings(true, "15.50", KnownBuilds.Fortnite1550);
        Assert.Equal([new ServerAssignment("15.50", true)], ServerPlan.For(older));
        Assert.Equal(1, KnownBuilds.ServerCount(older.Servers, older.FindSelectedBuild()));
    }

    [Fact]
    public void SettingsSavedBeforeGetItOnOnceAndALaterOffStays()
    {
        using var folder = new TempFolder();
        var store = new SettingsStore(folder.Combine("settings.json"));
        File.WriteAllText(store.FilePath, """{"Version": 5, "Servers": {"Instances": 1, "HostZeroCrisisFinale": false}}""");
        var migrated = store.Load();
        Assert.True(migrated.Servers.HostZeroCrisisFinale);
        migrated.Servers.HostZeroCrisisFinale = false;
        store.Save(migrated);
        Assert.False(store.Load().Servers.HostZeroCrisisFinale);
    }

    [Fact]
    public void ItStartsOnTheFinalesMap()
    {
        var build = Settings(true, "16.00", KnownBuilds.Fortnite1600).Builds[0];
        Assert.Contains("-CoreMode=BattleRoyale -CoreMap=/Yogurt/Levels/Apollo_Terrain_Yogurt?playlist=Playlist_Yogurt",
            LaunchArguments.Server(build, 5595, "CoreServer2", battleRoyale: true, playlist: KnownBuilds.ZeroCrisisFinale));
        Assert.DoesNotContain("-CoreMap", LaunchArguments.Server(build, 5595, "CoreServer1", battleRoyale: true));
    }
}
