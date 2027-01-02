using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Core.Launcher.Tests;

/// <summary>
/// The Combine's own server (CoreV2 #809, #828): 10.40 and later play it on Athena_Crucible, on a server started there that serves
/// only it, so with Host The Combine server on the launcher runs one more Battle Royale server with -CoreMap.
/// </summary>
public sealed class TheCombineServerTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    private static BuildSettings Build(string name, int changelist) =>
        new() { Name = name, Changelist = changelist, ServerArguments = "-epicapp=Fortnite -nullrhi", ServerDlls = [DllRole.Redirect, DllRole.Server] };

    private static LauncherSettings Settings(bool hostTheCombine, params BuildSettings[] builds)
    {
        var settings = new LauncherSettings { SelectedBuild = builds[0].Name };
        settings.Builds.AddRange(builds);
        settings.Servers.Instances = 1;
        settings.Servers.BattleRoyaleInstances = 1;
        settings.Servers.HostTheCombine = hostTheCombine;
        return settings;
    }

    private static ServerSlotView Slot(int instance) => new(instance, ServerState.Ready, 100 + instance, null, 0, [], "");

    [Fact]
    public void TenFortyAndLaterHaveTheCombine()
    {
        Assert.Equal("Playlist_Crucible_Solo", Assert.Single(KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1040)).Playlist);
        // Its map and playlist stay in the paks after 10.40 (Core-Launcher #26).
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1100Earlier));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1100));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1101));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1110));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1111));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1120));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1121));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1130));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1131));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1140));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1150));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1200));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1210));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1221));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1230));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1240));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1241));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1250));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1260));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1261));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1300));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1320));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1330));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1340));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1400));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1410));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1420));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1430));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1440));
        Assert.Contains(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1450));
        Assert.DoesNotContain(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1460));
        Assert.DoesNotContain(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1500));
        Assert.DoesNotContain(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1510));
        Assert.DoesNotContain(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1520));
        Assert.DoesNotContain(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1521));
        Assert.DoesNotContain(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1530));
        Assert.DoesNotContain(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1550));
        Assert.DoesNotContain(KnownBuilds.TheCombine, KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1600));
        Assert.Empty(KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1031));
        // An unsupported build past 10.40 isn't offered it.
        Assert.Empty(KnownBuilds.PlaylistServersOf(KnownBuilds.Fortnite1640 + 1));
        Assert.False(new ServerSettings().HostTheCombine);
    }

    [Fact]
    public void TheCombinesServerComesAfterTheBattleRoyaleOnesWhenItIsOn()
    {
        var on = Settings(true, Build("10.40", KnownBuilds.Fortnite1040));
        Assert.Equal(
            [new ServerAssignment("10.40", false), new ServerAssignment("10.40", true), new ServerAssignment("10.40", true, KnownBuilds.TheCombine)],
            ServerPlan.For(on));
        Assert.Equal(3, KnownBuilds.ServerCount(on.Servers, on.FindSelectedBuild()));

        var off = Settings(false, Build("10.40", KnownBuilds.Fortnite1040));
        Assert.Equal([new ServerAssignment("10.40", false), new ServerAssignment("10.40", true)], ServerPlan.For(off));
        Assert.Equal(2, KnownBuilds.ServerCount(off.Servers, off.FindSelectedBuild()));

        var later = Settings(true, Build("11.00", KnownBuilds.Fortnite1100));
        Assert.Equal(
            [new ServerAssignment("11.00", false), new ServerAssignment("11.00", true), new ServerAssignment("11.00", true, KnownBuilds.TheCombine)],
            ServerPlan.For(later));
        Assert.Equal(3, KnownBuilds.ServerCount(later.Servers, later.FindSelectedBuild()));

        // Another build ignores the setting.
        var other = Settings(true, Build("10.31", KnownBuilds.Fortnite1031));
        Assert.Equal([new ServerAssignment("10.31", false), new ServerAssignment("10.31", true)], ServerPlan.For(other));
        Assert.Equal(2, KnownBuilds.ServerCount(other.Servers, other.FindSelectedBuild()));
    }

    [Fact]
    public void TheCombinesServerStartsOnItsMap()
    {
        var build = Build("10.40", KnownBuilds.Fortnite1040);
        var combine = LaunchArguments.Server(build, 5595, "CoreServer3", battleRoyale: true, playlist: KnownBuilds.TheCombine);
        Assert.Contains("-CoreMode=BattleRoyale -CoreMap=/Game/Athena/Maps/Crucible/Athena_Crucible?playlistId=997", combine);

        Assert.DoesNotContain("-CoreMap", LaunchArguments.Server(build, 5595, "CoreServer2", battleRoyale: true));
        Assert.DoesNotContain("-CoreMap", LaunchArguments.Server(build, 5595, "CoreServer1", playlist: KnownBuilds.TheCombine));
    }

    [Fact]
    public void TheCombinesServerIsNeverMovedAndTakesNoOtherDemand()
    {
        var settings = Settings(true, Build("10.40", KnownBuilds.Fortnite1040), Build("10.31", KnownBuilds.Fortnite1031));
        settings.Servers.BattleRoyaleInstances = 0;
        var plan = ServerPlan.For(settings);
        Assert.Equal([new ServerAssignment("10.40", false), new ServerAssignment("10.40", true, KnownBuilds.TheCombine)], plan);

        var switcher = new ServerSwitcher(_time);
        switcher.Assign(plan, []);
        IReadOnlyList<ServerSlotView> slots = [Slot(1), Slot(2)];
        var players = new Dictionary<int, SessionPlayers?> { [1] = new(2, 4), [2] = new(0, 21) };
        ServerSwitch? Decide(params BuildDemand[] waiting) =>
            switcher.Decide(slots, slot => players[slot.Instance], waiting, demand => ServerPlan.Resolve(settings, demand));

        Assert.Null(Decide());
        _time.Advance(ServerSwitcher.IdleFor);

        // 10.31's players wait: the idle Combine server stays on The Combine.
        Assert.Null(Decide(new BuildDemand(KnownBuilds.Fortnite1031, true, 1)));
        // 10.40's normal players wait: it isn't one of their servers, so it doesn't count as taking them either.
        Assert.False(ServerPlan.Resolve(settings, new BuildDemand(KnownBuilds.Fortnite1040, true, 1))!.Same(plan[1]));
    }
}
