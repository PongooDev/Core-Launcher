using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Core.Launcher.Tests;

/// <summary>
/// Each server slot keeps its own server while the server counts change (Core-Launcher #27): its number, its mode and
/// playlist, and what the Servers page shows for it. The pool and the switcher run here as LauncherHost wires them.
/// </summary>
public sealed class ServerSlotTests : IDisposable
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
    private readonly ServerSwitcher _switcher;
    private readonly PlannedStarter _starter;
    private readonly ServerPool _pool;

    public ServerSlotTests()
    {
        _switcher = new ServerSwitcher(_time);
        _starter = new PlannedStarter(_switcher);
        _pool = new ServerPool(_starter, new LogChannel("Launcher"), _time);
    }

    public void Dispose() => _pool.Dispose();

    private static LauncherSettings Settings(string name, int changelist, int saveTheWorld, int battleRoyale, bool hostTheCombine = false)
    {
        var settings = new LauncherSettings { SelectedBuild = name };
        settings.Builds.Add(new BuildSettings { Name = name, Changelist = changelist, ServerDlls = [DllRole.Redirect, DllRole.Server] });
        settings.Servers.Instances = saveTheWorld;
        settings.Servers.BattleRoyaleInstances = battleRoyale;
        settings.Servers.HostTheCombine = hostTheCombine;
        return settings;
    }

    /// <summary>LauncherHost.Apply: the plan's entries get their slots, the pool keeps those, then a tick.</summary>
    private void Apply(LauncherSettings settings)
    {
        _pool.Configure(_switcher.Assign(ServerPlan.For(settings), _pool.Slots), TimeSpan.FromSeconds(180));
        _pool.SetEnabled(true);
        _pool.Tick();
    }

    /// <summary>What the Servers page shows for each slot (LauncherHost.ServerHosting).</summary>
    private List<(int Instance, ServerAssignment? Hosts)> Shown() => [.. _pool.Slots.Select(slot => (slot.Instance, _switcher.Hosting(slot)))];

    [Fact]
    public void TurningOnASaveTheWorldServerLeavesTheRunningBattleRoyaleOneInItsSlot()
    {
        // 1 Battle Royale server and 0 Save the World ones: turning one Save the World server on showed the running Battle
        // Royale server as Save the World and started the new one as Battle Royale.
        var battleRoyale = new ServerAssignment("4.5", true);
        var saveTheWorld = new ServerAssignment("4.5", false);
        var settings = Settings("4.5", 4166199, saveTheWorld: 0, battleRoyale: 1);
        Apply(settings);
        Assert.Equal([(1, battleRoyale)], _starter.Started);

        settings.Servers.Instances = 1;
        Apply(settings);
        Assert.Equal([(1, battleRoyale), (2, saveTheWorld)], _starter.Started);
        Assert.False(_starter.Servers[1].Terminated);
        Assert.Equal([(1, battleRoyale), (2, saveTheWorld)], Shown());

        // Off again: the Save the World server stops, the Battle Royale one keeps running.
        settings.Servers.Instances = 0;
        Apply(settings);
        _pool.Tick();
        Assert.True(_starter.Servers[2].Terminated);
        Assert.False(_starter.Servers[1].Terminated);
        Assert.Equal([(1, battleRoyale)], Shown());
    }

    [Fact]
    public void TurningOnABattleRoyaleServerLeavesTheCombinesServerOnTheCombine()
    {
        // The Combine's server running alone: one more Battle Royale server showed it as a normal one, and started the
        // new one as a second Combine server.
        var combine = new ServerAssignment("10.40", true, KnownBuilds.TheCombine);
        var battleRoyale = new ServerAssignment("10.40", true);
        var settings = Settings("10.40", KnownBuilds.Fortnite1040, saveTheWorld: 0, battleRoyale: 0, hostTheCombine: true);
        Apply(settings);
        Assert.Equal([(1, combine)], _starter.Started);

        settings.Servers.BattleRoyaleInstances = 1;
        Apply(settings);
        Assert.Equal([(1, combine), (2, battleRoyale)], _starter.Started);
        Assert.Null(_starter.Started[1].Hosts.Playlist);
        Assert.False(_starter.Servers[1].Terminated);
        Assert.Equal([(1, combine), (2, battleRoyale)], Shown());

        // Host The Combine server off: its server stops, not the normal one, which keeps its slot and name.
        settings.Servers.HostTheCombine = false;
        Apply(settings);
        _pool.Tick();
        Assert.True(_starter.Servers[1].Terminated);
        Assert.False(_starter.Servers[2].Terminated);
        Assert.Equal([(2, battleRoyale)], Shown());
    }

    [Fact]
    public void FewerServersOfAModeStopOnlyThatModesLastServer()
    {
        var settings = Settings("10.40", KnownBuilds.Fortnite1040, saveTheWorld: 1, battleRoyale: 2, hostTheCombine: true);
        Apply(settings);
        while (_pool.Slots.Any(slot => slot.ProcessId is null))
        {
            _pool.Tick();
        }

        Assert.Equal([1, 2, 3, 4], _starter.Started.Select(start => start.Instance));
        settings.Servers.BattleRoyaleInstances = 1;
        Apply(settings);
        _pool.Tick();

        Assert.Equal([3], _starter.Servers.Where(server => server.Value.Terminated).Select(server => server.Key));
        Assert.Equal(
            [(1, new ServerAssignment("10.40", false)), (2, new ServerAssignment("10.40", true)), (4, new ServerAssignment("10.40", true, KnownBuilds.TheCombine))],
            Shown());
    }

    [Fact]
    public void ANewSlotNeverTakesTheNumberOfAServerStillRunning()
    {
        // One mode off and another's count up at once: the Save the World server stops while the new Battle Royale one
        // starts, so the new one takes the next free number (and login), and a later slot takes the freed one.
        var settings = Settings("4.5", 4166199, saveTheWorld: 1, battleRoyale: 1);
        Apply(settings);
        _pool.Tick();
        Assert.Equal([1, 2], _starter.Started.Select(start => start.Instance));

        settings.Servers.Instances = 0;
        settings.Servers.BattleRoyaleInstances = 2;
        Assert.Equal([2, 3], _switcher.Assign(ServerPlan.For(settings), _pool.Slots));
        Apply(settings);
        Assert.True(_starter.Servers[1].Terminated);
        Assert.Equal([(2, new ServerAssignment("4.5", true)), (3, new ServerAssignment("4.5", true))], Shown());

        settings.Servers.Instances = 1;
        Apply(settings);
        Assert.Equal([(1, new ServerAssignment("4.5", false)), (2, new ServerAssignment("4.5", true)), (3, new ServerAssignment("4.5", true))], Shown());
    }

    [Fact]
    public void AnUnchangedPlanKeepsEverySlot()
    {
        var settings = Settings("4.5", 4166199, saveTheWorld: 2, battleRoyale: 2);
        var plan = ServerPlan.For(settings);
        Assert.Equal([1, 2, 3, 4], _switcher.Assign(plan, []));
        Assert.Equal([1, 2, 3, 4], _switcher.Assign(plan, []));
        Assert.Equal(plan, Enumerable.Range(1, 4).Select(instance => _switcher.Assignment(instance)!));
    }

    /// <summary>As LauncherHost's starter: a slot starts as its assignment, recorded as what its server hosts.</summary>
    private sealed class PlannedStarter(ServerSwitcher switcher) : IServerStarter
    {
        public List<(int Instance, ServerAssignment Hosts)> Started { get; } = [];

        public Dictionary<int, ReadyServer> Servers { get; } = [];

        public string? Blocker() => null;

        public IServerInstance Start(int instance)
        {
            var hosts = switcher.Assignment(instance) ?? throw new InvalidOperationException($"Slot {instance} has no entry of the plan");
            switcher.Started(instance, hosts);
            Started.Add((instance, hosts));
            var server = new ReadyServer(1000 + Started.Count);
            Servers[instance] = server;
            return server;
        }

        public SessionCheck Session(int instance, DateTimeOffset startedAt, IReadOnlyList<int> ports) => SessionCheck.Listed;
    }

    private sealed class ReadyServer(int id) : IServerInstance
    {
        private readonly TaskCompletionSource<uint> _exited = new();

        public int Id => id;

        public bool Terminated { get; private set; }

        public Task<uint> Exited => _exited.Task;

        public Task Ready => Task.CompletedTask;

        public Task Finished => _exited.Task;

        public void Terminate()
        {
            Terminated = true;
            _exited.TrySetResult(1);
        }

        public IReadOnlyList<int> UdpPorts() => [];

        public void Dispose()
        {
        }
    }
}
