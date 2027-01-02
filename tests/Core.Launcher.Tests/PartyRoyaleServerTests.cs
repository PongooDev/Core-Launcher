using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Core.Launcher.Tests;

/// <summary>
/// Party Royale's own server (CoreV2 46d08eca, Core-Backend db62b719): 12.50 and later play Playlist_Papaya on Apollo_Papaya,
/// on a server started there that serves only Party Royale's playlists, so with Host a Party Royale server on the launcher
/// runs one more Battle Royale server with -CoreMap.
/// </summary>
public sealed class PartyRoyaleServerTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));

    private static BuildSettings Build(string name, int changelist) =>
        new() { Name = name, Changelist = changelist, ServerArguments = "-epicapp=Fortnite -nullrhi", ServerDlls = [DllRole.Redirect, DllRole.Server] };

    private static LauncherSettings Settings(bool hostPartyRoyale, params BuildSettings[] builds)
    {
        var settings = new LauncherSettings { SelectedBuild = builds[0].Name };
        settings.Builds.AddRange(builds);
        settings.Servers.Instances = 1;
        settings.Servers.BattleRoyaleInstances = 1;
        settings.Servers.HostTheCombine = false;
        settings.Servers.HostCreative = false;
        settings.Servers.HostPartyRoyale = hostPartyRoyale;
        return settings;
    }

    private static ServerSlotView Slot(int instance) => new(instance, ServerState.Ready, 100 + instance, null, 0, [], "");

    [Fact]
    public void TwelveFiftyAndLaterHavePartyRoyale()
    {
        Assert.Equal("Playlist_Papaya", KnownBuilds.PartyRoyale.Playlist);
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1250));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1260));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1261));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1300));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1320));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1330));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1340));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1400));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1410));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1420));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1430));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1440));
        Assert.Equal([KnownBuilds.TheCombine, KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1450));
        Assert.Equal([KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1460));
        Assert.Equal([KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1500));
        Assert.Equal([KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1510));
        Assert.Equal([KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1520));
        Assert.Equal([KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1521));
        Assert.Equal([KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1530));
        Assert.Equal([KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1550));
        Assert.Equal([KnownBuilds.Creative, KnownBuilds.PartyRoyale, KnownBuilds.BattleRoyaleIsland, KnownBuilds.ZeroCrisisFinale], KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1600));
        Assert.DoesNotContain(KnownBuilds.PartyRoyale, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1241));
        Assert.DoesNotContain(KnownBuilds.PartyRoyale, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1240));
        Assert.DoesNotContain(KnownBuilds.PartyRoyale, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1200));
        // An unsupported build past 16.30 isn't offered it.
        Assert.Empty(KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1630 + 1));
        // Off by default, as The Combine's.
        Assert.False(new ServerSettings().HostPartyRoyale);
    }

    [Fact]
    public void PartyRoyalesServerComesAfterTheOtherPlaylistServersWhenItIsOn()
    {
        var on = Settings(true, Build("12.50", KnownBuilds.Fortnite1250));
        Assert.Equal(
            [new ServerAssignment("12.50", false), new ServerAssignment("12.50", true), new ServerAssignment("12.50", true, KnownBuilds.PartyRoyale)],
            ServerPlan.For(on));
        Assert.Equal(3, KnownBuilds.ServerCount(on.Servers, on.FindSelectedBuild()));

        var all = Settings(true, Build("12.50", KnownBuilds.Fortnite1250));
        all.Servers.HostTheCombine = true;
        all.Servers.HostCreative = true;
        Assert.Equal(
            [new ServerAssignment("12.50", false), new ServerAssignment("12.50", true), new ServerAssignment("12.50", true, KnownBuilds.TheCombine),
             new ServerAssignment("12.50", true, KnownBuilds.Creative), new ServerAssignment("12.50", true, KnownBuilds.PartyRoyale)],
            ServerPlan.For(all));
        Assert.Equal(5, KnownBuilds.ServerCount(all.Servers, all.FindSelectedBuild()));

        var off = Settings(false, Build("12.50", KnownBuilds.Fortnite1250));
        Assert.Equal([new ServerAssignment("12.50", false), new ServerAssignment("12.50", true)], ServerPlan.For(off));
        Assert.Equal(2, KnownBuilds.ServerCount(off.Servers, off.FindSelectedBuild()));

        // An older build ignores the setting.
        var older = Settings(true, Build("12.41", KnownBuilds.Fortnite1241));
        Assert.Equal([new ServerAssignment("12.41", false), new ServerAssignment("12.41", true)], ServerPlan.For(older));
        Assert.Equal(2, KnownBuilds.ServerCount(older.Servers, older.FindSelectedBuild()));
    }

    [Fact]
    public void PartyRoyalesServerStartsOnItsIsland()
    {
        var build = Build("12.50", KnownBuilds.Fortnite1250);
        var papaya = LaunchArguments.Server(build, 5595, "CoreServer3", battleRoyale: true, playlist: KnownBuilds.PartyRoyale);
        Assert.Contains("-CoreMode=BattleRoyale -CoreMap=/Game/Athena/Apollo/Maps/Special/Papaya/Apollo_Papaya?playlist=Playlist_Papaya", papaya);

        Assert.DoesNotContain("-CoreMap", LaunchArguments.Server(build, 5595, "CoreServer2", battleRoyale: true));
        Assert.DoesNotContain("-CoreMap", LaunchArguments.Server(build, 5595, "CoreServer1", playlist: KnownBuilds.PartyRoyale));
    }

    [Fact]
    public void PartyRoyalesServerIsNeverMovedAndTakesNoOtherDemand()
    {
        var settings = Settings(true, Build("12.50", KnownBuilds.Fortnite1250), Build("12.41", KnownBuilds.Fortnite1241));
        settings.Servers.BattleRoyaleInstances = 0;
        var plan = ServerPlan.For(settings);
        Assert.Equal([new ServerAssignment("12.50", false), new ServerAssignment("12.50", true, KnownBuilds.PartyRoyale)], plan);

        var switcher = new ServerSwitcher(_time);
        switcher.Assign(plan, []);
        IReadOnlyList<ServerSlotView> slots = [Slot(1), Slot(2)];
        var players = new Dictionary<int, SessionPlayers?> { [1] = new(2, 4), [2] = new(0, 48) };
        ServerSwitch? Decide(params BuildDemand[] waiting) =>
            switcher.Decide(slots, slot => players[slot.Instance], waiting, demand => ServerPlan.Resolve(settings, demand));

        Assert.Null(Decide());
        _time.Advance(ServerSwitcher.IdleFor);

        // 12.41's players wait: the idle Party Royale server stays on Party Royale.
        Assert.Null(Decide(new BuildDemand(KnownBuilds.Fortnite1241, true, 1)));
        // 12.50's normal players wait: it isn't one of their servers.
        Assert.False(ServerPlan.Resolve(settings, new BuildDemand(KnownBuilds.Fortnite1250, true, 1))!.Same(plan[1]));
    }
}
