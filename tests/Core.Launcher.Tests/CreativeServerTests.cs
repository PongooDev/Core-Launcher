using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>
/// Creative's own server (CoreV2 #1109, 74bb135a): 12.00 and later have Creative_NoApollo_Terrain, Creative's map without
/// the Battle Royale island, and a server started there serves only Playlist_PlaygroundV2, so with Host a Creative server
/// on the launcher runs one more Battle Royale server with -CoreMap.
/// </summary>
public sealed class CreativeServerTests
{
    private static BuildSettings Build(string name, int changelist) =>
        new() { Name = name, Changelist = changelist, ServerArguments = "-epicapp=Fortnite -nullrhi", ServerDlls = [DllRole.Redirect, DllRole.Server] };

    private static LauncherSettings Settings(bool hostCreative, bool hostTheCombine, BuildSettings build)
    {
        var settings = new LauncherSettings { SelectedBuild = build.Name };
        settings.Builds.Add(build);
        settings.Servers.Instances = 1;
        settings.Servers.BattleRoyaleInstances = 1;
        settings.Servers.HostCreative = hostCreative;
        settings.Servers.HostTheCombine = hostTheCombine;
        return settings;
    }

    [Fact]
    public void TwelveAndLaterHaveCreativesServer()
    {
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1200));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1210));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1221));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1230Earlier));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1230));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1240));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1241));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1250));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1260));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1261));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1300));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1320));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1330));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1340));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1400));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1410));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1420));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1430));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1440));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1450));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1460));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1500));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1510));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1520));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1521));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1530));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1550));
        Assert.Contains(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1600));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1241));

        // 14.60 dropped The Combine's playlist and kept its map: a server there ends itself (Core-Launcher #37).
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1450));
        foreach (var changelist in new[] { KnownBuilds.Fortnite1460, KnownBuilds.Fortnite1500, KnownBuilds.Fortnite1510, KnownBuilds.Fortnite1550, KnownBuilds.Fortnite1600, KnownBuilds.Fortnite1610, KnownBuilds.Fortnite1620, KnownBuilds.Fortnite1630, KnownBuilds.Fortnite1640 })
        {
            Assert.DoesNotContain(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(changelist));
        }

        // 11.x's paks have no Creative_NoApollo_Terrain: Creative stays on the Battle Royale servers.
        Assert.DoesNotContain(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1150));
        Assert.DoesNotContain(KnownBuilds.Creative, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1131));
        Assert.Empty(KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite700));
        Assert.Empty(KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1640 + 1));
        Assert.Equal("Playlist_PlaygroundV2", KnownBuilds.Creative.Playlist);
        Assert.True(new ServerSettings().HostCreative);
    }

    [Fact]
    public void CreativesServerIsTurnedOnOnceForOlderSettings()
    {
        // v1.8.3 saved HostCreative false for everyone, so version 3 files get it on once; a later off stays off.
        using var folder = new TempFolder();
        var store = new SettingsStore(folder.Combine("settings.json"));
        File.WriteAllText(store.FilePath, """{"Version": 3, "Servers": {"Instances": 1, "HostCreative": false, "HostTheCombine": false}}""");
        var migrated = store.Load();
        Assert.True(migrated.Servers.HostCreative);
        Assert.False(migrated.Servers.HostTheCombine);
        Assert.Equal(1, migrated.Servers.Instances);
        Assert.Equal(SettingsStore.CurrentVersion, migrated.Version);

        migrated.Servers.HostCreative = false;
        store.Save(migrated);
        Assert.False(store.Load().Servers.HostCreative);

        // Files from before v1.8.3 never had the key.
        File.WriteAllText(store.FilePath, """{"Version": 2, "Servers": {"Instances": 1}}""");
        Assert.True(store.Load().Servers.HostCreative);

        // A fresh install has no file.
        File.Delete(store.FilePath);
        Assert.True(store.Load().Servers.HostCreative);
    }

    [Fact]
    public void CreativesServerComesAfterTheCombinesWhenItIsOn()
    {
        var both = Settings(true, true, Build("12.30", KnownBuilds.Fortnite1230));
        Assert.Equal(
            [new ServerAssignment("12.30", false), new ServerAssignment("12.30", true),
             new ServerAssignment("12.30", true, KnownBuilds.TheCombine), new ServerAssignment("12.30", true, KnownBuilds.Creative)],
            ServerPlan.For(both));
        Assert.Equal(4, KnownBuilds.ServerCount(both.Servers, both.FindSelectedBuild()));

        var creative = Settings(true, false, Build("12.00", KnownBuilds.Fortnite1200));
        Assert.Equal(
            [new ServerAssignment("12.00", false), new ServerAssignment("12.00", true), new ServerAssignment("12.00", true, KnownBuilds.Creative)],
            ServerPlan.For(creative));
        Assert.Equal(3, KnownBuilds.ServerCount(creative.Servers, creative.FindSelectedBuild()));

        var off = Settings(false, false, Build("12.30", KnownBuilds.Fortnite1230));
        Assert.Equal([new ServerAssignment("12.30", false), new ServerAssignment("12.30", true)], ServerPlan.For(off));

        // An older build ignores the setting, its Combine server unchanged.
        var older = Settings(true, true, Build("11.50", KnownBuilds.Fortnite1150));
        Assert.Equal(
            [new ServerAssignment("11.50", false), new ServerAssignment("11.50", true), new ServerAssignment("11.50", true, KnownBuilds.TheCombine)],
            ServerPlan.For(older));
        Assert.Equal(3, KnownBuilds.ServerCount(older.Servers, older.FindSelectedBuild()));
    }

    [Fact]
    public void CreativesServerStartsOnItsMap()
    {
        var build = Build("12.30", KnownBuilds.Fortnite1230);
        var creative = LaunchArguments.Server(build, 5595, "CoreServer3", battleRoyale: true, playlist: KnownBuilds.Creative);
        Assert.Contains("-CoreMode=BattleRoyale -CoreMap=/Game/Creative/Maps/Creative_NoApollo_Terrain?playlist=Playlist_PlaygroundV2", creative);
        Assert.DoesNotContain("-CoreMap", LaunchArguments.Server(build, 5595, "CoreServer2", battleRoyale: true));
    }
}
