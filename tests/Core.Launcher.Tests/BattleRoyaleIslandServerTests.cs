using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Core.Launcher.Tests;

/// <summary>
/// The Battle Royale map as a Creative island (CoreV2 7cca0fb17, Core-Backend a1aead5f): on 13.00 and later a Battle Royale
/// server started with -CoreCreativeBattleRoyaleIsland, on the build's own map, serves only Creative with that island.
/// </summary>
public sealed class BattleRoyaleIslandServerTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));

    private static BuildSettings Build(string name, int changelist) =>
        new() { Name = name, Changelist = changelist, ServerArguments = "-epicapp=Fortnite -nullrhi", ServerDlls = [DllRole.Redirect, DllRole.Server] };

    private static LauncherSettings Settings(bool hostIsland, params BuildSettings[] builds)
    {
        var settings = new LauncherSettings { SelectedBuild = builds[0].Name };
        settings.Builds.AddRange(builds);
        settings.Servers.Instances = 1;
        settings.Servers.BattleRoyaleInstances = 1;
        settings.Servers.HostCreative = false;
        settings.Servers.HostBattleRoyaleIsland = hostIsland;
        return settings;
    }

    private static ServerSlotView Slot(int instance) => new(instance, ServerState.Ready, 100 + instance, null, 0, [], "");

    [Fact]
    public void ThirteenAndLaterHaveTheIsland()
    {
        foreach (var changelist in new[] { KnownBuilds.Fortnite1300, KnownBuilds.Fortnite1340, KnownBuilds.Fortnite1400, KnownBuilds.Fortnite1460, KnownBuilds.Fortnite1500, KnownBuilds.Fortnite1530, KnownBuilds.Fortnite1550, KnownBuilds.Fortnite1600, KnownBuilds.Fortnite1610, KnownBuilds.Fortnite1620, KnownBuilds.Fortnite1630, KnownBuilds.Fortnite1640 })
        {
            Assert.Contains(KnownBuilds.BattleRoyaleIsland, KnownBuilds.PlaylistServersOf(changelist));
        }

        foreach (var changelist in new[] { KnownBuilds.Fortnite1200, KnownBuilds.Fortnite1250, KnownBuilds.Fortnite1261, KnownBuilds.Fortnite1640 + 1 })
        {
            Assert.DoesNotContain(KnownBuilds.BattleRoyaleIsland, KnownBuilds.PlaylistServersOf(changelist));
        }

        Assert.NotEqual(KnownBuilds.Creative, KnownBuilds.BattleRoyaleIsland);
        Assert.False(new ServerSettings().HostBattleRoyaleIsland);
    }

    [Fact]
    public void ItsServerComesLastWhenItIsOn()
    {
        var on = Settings(true, Build("13.00", KnownBuilds.Fortnite1300));
        on.Servers.HostTheCombine = on.Servers.HostCreative = on.Servers.HostPartyRoyale = true;
        Assert.Equal(
            [new ServerAssignment("13.00", false), new ServerAssignment("13.00", true), new ServerAssignment("13.00", true, KnownBuilds.TheCombine),
             new ServerAssignment("13.00", true, KnownBuilds.Creative), new ServerAssignment("13.00", true, KnownBuilds.PartyRoyale), new ServerAssignment("13.00", true, KnownBuilds.BattleRoyaleIsland)],
            ServerPlan.For(on));
        Assert.Equal(6, KnownBuilds.ServerCount(on.Servers, on.FindSelectedBuild()));

        var off = Settings(false, Build("13.00", KnownBuilds.Fortnite1300));
        Assert.Equal([new ServerAssignment("13.00", false), new ServerAssignment("13.00", true)], ServerPlan.For(off));

        // An older build ignores the setting.
        var older = Settings(true, Build("12.61", KnownBuilds.Fortnite1261));
        Assert.Equal([new ServerAssignment("12.61", false), new ServerAssignment("12.61", true)], ServerPlan.For(older));
        Assert.Equal(2, KnownBuilds.ServerCount(older.Servers, older.FindSelectedBuild()));
    }

    [Fact]
    public void ItsServerStartsOnTheBuildsMapWithTheSwitch()
    {
        var build = Build("15.30", KnownBuilds.Fortnite1530);
        var island = LaunchArguments.Server(build, 5595, "CoreServer3", battleRoyale: true, playlist: KnownBuilds.BattleRoyaleIsland);
        Assert.EndsWith("-CoreMode=BattleRoyale -CoreCreativeBattleRoyaleIsland", island);
        Assert.DoesNotContain("-CoreMap", island);

        foreach (var other in new[] { null, KnownBuilds.Creative, KnownBuilds.PartyRoyale })
        {
            Assert.DoesNotContain("-CoreCreativeBattleRoyaleIsland", LaunchArguments.Server(build, 5595, "CoreServer2", battleRoyale: true, playlist: other));
        }
    }

    [Fact]
    public void TurningItOnLeavesTheOtherServersAsTheyAre()
    {
        var settings = Settings(false, Build("15.30", KnownBuilds.Fortnite1530));
        settings.Servers.HostCreative = true;
        var switcher = new ServerSwitcher(_time);
        Assert.Equal([1, 2, 3], switcher.Assign(ServerPlan.For(settings), []));

        settings.Servers.HostBattleRoyaleIsland = true;
        Assert.Equal([1, 2, 3, 4], switcher.Assign(ServerPlan.For(settings), [Slot(1), Slot(2), Slot(3)]));
        Assert.Equal(KnownBuilds.Creative, switcher.Assignment(3)!.Playlist);
        Assert.Equal(KnownBuilds.BattleRoyaleIsland, switcher.Assignment(4)!.Playlist);

        // Creative off: its server goes, the island's keeps its number.
        settings.Servers.HostCreative = false;
        Assert.Equal([1, 2, 4], switcher.Assign(ServerPlan.For(settings), [Slot(1), Slot(2), Slot(3), Slot(4)]));
    }

    [Fact]
    public void ItsServerIsNeverMovedAndTakesNoOtherDemand()
    {
        var settings = Settings(true, Build("13.00", KnownBuilds.Fortnite1300), Build("12.41", KnownBuilds.Fortnite1241));
        settings.Servers.BattleRoyaleInstances = 0;
        var plan = ServerPlan.For(settings);
        Assert.Equal([new ServerAssignment("13.00", false), new ServerAssignment("13.00", true, KnownBuilds.BattleRoyaleIsland)], plan);

        var switcher = new ServerSwitcher(_time);
        switcher.Assign(plan, []);
        IReadOnlyList<ServerSlotView> slots = [Slot(1), Slot(2)];
        var players = new Dictionary<int, SessionPlayers?> { [1] = new(2, 4), [2] = new(0, 16) };
        ServerSwitch? Decide(params BuildDemand[] waiting) =>
            switcher.Decide(slots, slot => players[slot.Instance], waiting, demand => ServerPlan.Resolve(settings, demand));

        Assert.Null(Decide());
        _time.Advance(ServerSwitcher.IdleFor);
        Assert.Null(Decide(new BuildDemand(KnownBuilds.Fortnite1241, true, 1)));
        Assert.False(ServerPlan.Resolve(settings, new BuildDemand(KnownBuilds.Fortnite1300, true, 1))!.Same(plan[1]));
    }
}
