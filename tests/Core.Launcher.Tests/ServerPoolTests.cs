using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Servers;
using Microsoft.Extensions.Time.Testing;

namespace Core.Launcher.Tests;

public sealed class ServerPoolTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 19, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeStarter _starter = new();
    private readonly LogChannel _log = new("Launcher");

    private ServerPool Pool(int instances = 2, int readyTimeoutSeconds = 180)
    {
        var pool = new ServerPool(_starter, _log, _time);
        pool.Configure(instances, TimeSpan.FromSeconds(readyTimeoutSeconds));
        pool.SetEnabled(true);
        return pool;
    }

    private void Advance(ServerPool pool, int seconds)
    {
        for (var second = 0; second < seconds; ++second)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            pool.Tick();
        }
    }

    [Fact]
    public void BootsOneServerAtATime()
    {
        using var pool = Pool();

        Assert.Single(_starter.Started);
        Assert.Equal([ServerState.Starting, ServerState.Waiting], pool.Slots.Select(slot => slot.State));

        Advance(pool, 30);
        Assert.Single(_starter.Started);

        _starter.Started[0].SetReady();
        pool.Tick();
        Assert.Equal(2, _starter.Started.Count);
        Assert.Equal([ServerState.Ready, ServerState.Starting], pool.Slots.Select(slot => slot.State));
        Assert.Equal([1, 2], _starter.Started.Select(server => server.Instance));

        _starter.Started[1].SetReady();
        pool.Tick();
        Assert.All(pool.Slots, slot => Assert.Equal(ServerState.Ready, slot.State));
        Assert.Equal("UDP 7777", pool.Slots[0].Note);
    }

    [Fact]
    public void ACrashedServerStartsAgainAsBeforeAndItsSlotRemembersTheCrash()
    {
        using var pool = Pool(instances: 1);
        _starter.Started[0].SetReady();
        pool.Tick();
        _starter.Started[0].Exit(0xC0000005);
        pool.Tick();
        Assert.True(pool.Slots[0] is { Recovering: true, Crashes: 1, LastCrash.Code: 0xC0000005 });

        Advance(pool, 6);
        Assert.Equal(2, _starter.Started.Count);
        Assert.True(pool.Slots[0] is { State: ServerState.Starting, Recovering: true });
        _starter.Started[1].SetReady();
        pool.Tick();
        Assert.True(pool.Slots[0] is { State: ServerState.Ready, Recovering: false, Crashes: 1 });

        // Hosting off and on again doesn't lose it, the player's own Dismiss does.
        pool.SetEnabled(false);
        pool.Tick();
        Assert.Empty(pool.Slots);
        pool.SetEnabled(true);
        Assert.Equal(1, pool.Slots[0].Crashes);
        pool.DismissCrash(1);
        Assert.True(pool.Slots[0] is { Crashes: 0, LastCrash: null });
    }

    [Fact]
    public void AMatchThatEndedAndAServerThatWasStoppedAreNoCrashes()
    {
        using var pool = Pool(instances: 1);
        _starter.Started[0].SetReady();
        pool.Tick();
        _starter.Started[0].Exit(0);
        Advance(pool, 6);
        _starter.Started[1].SetReady();
        pool.Tick();
        pool.Restart(1);
        Advance(pool, 6);
        // Closed in its console window.
        _starter.Started[2].Exit(0xC000013A);
        pool.Tick();
        Assert.True(pool.Slots[0] is { Crashes: 0, Recovering: false, Restarts: 3 });
    }

    /// <summary>The timer looks once a second; the time here stands still, so only the server's own signals can move the pool on.</summary>
    [Fact]
    public async Task TheNextServerStartsAtTheReadyOfTheOneBeforeWithoutWaitingForTheTimer()
    {
        using var pool = Pool();
        pool.StartTimer();
        _starter.Started[0].SetReady();
        await Until(() => pool.Slots[1].State == ServerState.Starting);
        Assert.Equal(2, _starter.Started.Count);

        _starter.Sessions = SessionCheck.Pending;
        _starter.Started[1].SetReady();
        await Until(() => pool.Slots[1].State == ServerState.Registering);
        _starter.Sessions = SessionCheck.Listed;
        pool.Wake();
        await Until(() => pool.Slots[1].State == ServerState.Ready);
    }

    [Fact]
    public async Task TheListOfServersNeverWaitsForOneThatIsBeingStarted()
    {
        _starter.Blocked = "not yet";
        using var pool = Pool(instances: 1);
        _starter.Blocked = null;
        using var starting = new ManualResetEventSlim();
        using var disk = new ManualResetEventSlim();
        _starter.Starting = () =>
        {
            starting.Set();
            disk.Wait(TimeSpan.FromSeconds(30));
        };

        var tick = Task.Run(pool.Tick, TestContext.Current.CancellationToken);
        Assert.True(starting.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        var slots = await Task.Run(() => pool.Slots, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(ServerState.Waiting, Assert.Single(slots).State);

        disk.Set();
        await tick;
        Assert.Equal(ServerState.Starting, pool.Slots[0].State);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var wait = 0; wait < 1000 && !condition(); wait++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }

    [Fact]
    public void RestartsAServerThatNeverGetsReady()
    {
        using var pool = Pool(instances: 1, readyTimeoutSeconds: 180);
        var first = _starter.Started[0];

        Advance(pool, 179);
        Assert.False(first.Terminated);
        Advance(pool, 1);
        Assert.True(first.Terminated);
        Assert.Equal(ServerState.Stopping, pool.Slots[0].State);

        pool.Tick();
        Assert.Equal(ServerState.Waiting, pool.Slots[0].State);
        Assert.Equal(1, pool.Slots[0].Restarts);

        Advance(pool, 4);
        Assert.Single(_starter.Started);
        Advance(pool, 1);
        Assert.Equal(2, _starter.Started.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASlowServerThatStillMovesGetsMoreTime(bool byLog)
    {
        using var pool = Pool(instances: 1);
        var server = _starter.Started[0];
        void Move()
        {
            if (byLog)
            {
                server.LogLines++;
            }
            else
            {
                server.ProcessorTime += TimeSpan.FromMilliseconds(100);
            }

            Advance(pool, 1);
        }

        for (var second = 0; second < 599; ++second)
        {
            Move();
        }

        Assert.False(server.Terminated);
        Assert.Equal("still starting, this PC is slow, 599 s", pool.Slots[0].Note);
        Move();
        Assert.True(server.Terminated);
        pool.Tick();
        Assert.Contains("it wasn't ready after 600 s", pool.Slots[0].Note);
    }

    [Fact]
    public void ASlowServerThatStandsStillIsRestarted()
    {
        using var pool = Pool(instances: 1);
        var server = _starter.Started[0];
        for (var second = 0; second < 300; ++second)
        {
            server.LogLines++;
            Advance(pool, 1);
        }

        Advance(pool, 29);
        Assert.False(server.Terminated);
        Advance(pool, 1);
        Assert.True(server.Terminated);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(400)]
    public void AHostsOwnReadyTimeoutIsKept(int seconds)
    {
        using var pool = Pool(instances: 1, readyTimeoutSeconds: seconds);
        var server = _starter.Started[0];
        for (var second = 0; second < seconds; ++second)
        {
            Assert.False(server.Terminated);
            server.LogLines++;
            Advance(pool, 1);
        }

        Assert.True(server.Terminated);
    }

    [Fact]
    public void AServerWithoutALogIsStoppedAndTriedAgainNowAndThen()
    {
        _starter.Sessions = SessionCheck.Pending;
        using var pool = Pool(instances: 1);
        Advance(pool, 60);
        _starter.Started[0].LogProblem = "no log in this folder";
        Advance(pool, 1);
        Assert.Equal("no log in this folder", pool.Slots[0].Note);

        // Its ready timeout and the wait for its session both have to pass: it may run well.
        Advance(pool, 298);
        Assert.False(_starter.Started[0].Terminated);
        Advance(pool, 1);
        Assert.True(_starter.Started[0].Terminated);

        pool.Tick();
        Assert.True(pool.Slots[0].Held);
        // The fake clock is in UTC: started at 12:00, stopped after 6 minutes.
        Assert.Equal("no log in this folder. Trying again at 12:21", pool.Slots[0].Note);
        Advance(pool, 899);
        Assert.Single(_starter.Started);
        Advance(pool, 1);
        Assert.Equal(2, _starter.Started.Count);
        Assert.False(pool.Slots[0].Held);

        // From the second stop in a row on it waits half an hour.
        _starter.Started[1].LogProblem = "no log in this folder";
        Advance(pool, 360);
        pool.Tick();
        Advance(pool, 1799);
        Assert.Equal(2, _starter.Started.Count);
        Assert.True(pool.Slots[0].Held);
        Advance(pool, 1);
        Assert.Equal(3, _starter.Started.Count);

        _starter.Started[2].LogProblem = "no log in this folder";
        Advance(pool, 360);
        pool.Tick();
        pool.Restart(1);
        Assert.Equal(4, _starter.Started.Count);
        Assert.False(pool.Slots[0].Held);
    }

    [Fact]
    public void AHeldServerStartsAgainOnceItsBuildIsElsewhere()
    {
        _starter.Sessions = SessionCheck.Pending;
        using var pool = Pool(instances: 2);
        _starter.Started[0].LogProblem = "no log in this folder";
        Advance(pool, 360);
        pool.Tick();
        Assert.Equal([1, 2], _starter.Started.Select(server => server.Instance)); // the one behind it isn't held back

        _starter.Started[1].SetReady();
        _starter.Sessions = SessionCheck.Listed;
        _starter.Folder = @"C:\Games\15.00";
        pool.Tick();
        Assert.Equal([1, 2, 1], _starter.Started.Select(server => server.Instance));
    }

    [Fact]
    public void AServerWithoutALogIsReadyOnceItsSessionIsListed()
    {
        _starter.Sessions = SessionCheck.Pending;
        using var pool = Pool(instances: 1);
        _starter.Started[0].LogProblem = "no log in this folder";
        Advance(pool, 200);
        _starter.Sessions = SessionCheck.Listed;
        pool.Tick();
        Assert.Equal(ServerState.Ready, pool.Slots[0].State);
        Advance(pool, 3600);
        Assert.False(_starter.Started[0].Terminated);
    }

    [Fact]
    public void ZeroReadyTimeoutWaitsForever()
    {
        using var pool = Pool(instances: 1, readyTimeoutSeconds: 0);
        Advance(pool, 3600);
        Assert.False(_starter.Started[0].Terminated);
    }

    [Fact]
    public void CrashesBackOffAndReadyResetsTheBackoff()
    {
        using var pool = Pool(instances: 1);

        _starter.Started[0].Exit(0xC0000005);
        pool.Tick();
        Advance(pool, 5);
        Assert.Equal(2, _starter.Started.Count);

        _starter.Started[1].Exit(1);
        pool.Tick();
        Advance(pool, 9);
        Assert.Equal(2, _starter.Started.Count);
        Advance(pool, 1);
        Assert.Equal(3, _starter.Started.Count);

        _starter.Started[2].SetReady();
        pool.Tick();
        _starter.Started[2].Exit(1);
        pool.Tick();
        Advance(pool, 5);
        Assert.Equal(4, _starter.Started.Count);
        Assert.Equal(3, pool.Slots[0].Restarts);
    }

    [Fact]
    public void WaitsWhileTheStarterIsBlocked()
    {
        _starter.Blocked = "waiting for the backend";
        using var pool = Pool();
        Advance(pool, 10);

        Assert.Empty(_starter.Started);
        Assert.Equal("waiting for the backend", pool.Slots[0].Note);

        _starter.Blocked = null;
        pool.Tick();
        Assert.Single(_starter.Started);
    }

    [Fact]
    public void AFailedStartIsRetriedWithBackoff()
    {
        _starter.Failure = "Release v1 has no Core.dll";
        using var pool = Pool(instances: 1);

        Assert.Equal("Release v1 has no Core.dll", pool.Slots[0].Note);
        _starter.Failure = null;
        Advance(pool, 4);
        Assert.Empty(_starter.Started);
        Advance(pool, 1);
        Assert.Single(_starter.Started);
    }

    [Fact]
    public void WhyAStartFailedStaysUpWhileTheNextOneWaits()
    {
        _starter.Failure = "Release v1 has no Core.dll";
        using var pool = Pool(instances: 1);
        Advance(pool, 2);
        Assert.Equal("next start in 3 s: Release v1 has no Core.dll", pool.Slots[0].Note);
    }

    [Fact]
    public void CountsTheStartsThatFailedInARow()
    {
        using var pool = Pool(instances: 1);
        for (var start = 1; start <= 3; ++start)
        {
            _starter.Started[^1].Exit(0xC0000409);
            pool.Tick();
            Assert.Equal((start, false, null), (pool.Slots[0].FailedStarts, pool.Slots[0].TimedOut, pool.Slots[0].Hint));
            Advance(pool, 25);
        }

        pool.Restart(1);
        Advance(pool, 1);
        Assert.Equal(0, pool.Slots[0].FailedStarts);
    }

    [Fact]
    public void AServerThatStopsBeforeItIsReadySaysSoWithWhatIsWrong()
    {
        using var pool = Pool(instances: 1);
        _starter.Started[0].Exit(0xC0000005);
        pool.Tick();
        Advance(pool, 1);
        Assert.StartsWith("next start in", pool.Slots[0].Note, StringComparison.Ordinal);
        Assert.Contains("it stopped before it was ready, 0xC0000005", pool.Slots[0].Note);

        _starter.Hint = "Only 0.5 GB of memory is free";
        Advance(pool, 10);
        _starter.Started[1].Exit(1);
        pool.Tick();
        Advance(pool, 1);
        Assert.Contains("(2 failed starts in a row). Only 0.5 GB of memory is free", pool.Slots[0].Note);
    }

    [Fact]
    public void AServerThatExitsAfterItsMatchHasNoProblem()
    {
        using var pool = Pool(instances: 1);
        _starter.Started[0].SetReady();
        pool.Tick();
        _starter.Started[0].Exit(0);
        pool.Tick();
        Advance(pool, 1);
        Assert.Matches(@"^next start in \d+ s$", pool.Slots[0].Note);
    }

    [Fact]
    public void LowMemoryIsNamedOnlyWhenAServerDoesNotFit()
    {
        Assert.Contains("Only 1.0 GB", BootRoom.LowMemory(new PcResources(1L << 30, 8, 0)));
        Assert.Null(BootRoom.LowMemory(new PcResources(8L << 30, 8, 0)));
        Assert.Null(BootRoom.LowMemory(new PcResources(null, 8, 0)));
    }

    [Fact]
    public void RestartStartsAgainRightAwayWithoutBackoff()
    {
        using var pool = Pool(instances: 1);
        _starter.Started[0].SetReady();
        pool.Tick();

        pool.Restart(1);
        Assert.True(_starter.Started[0].Terminated);
        pool.Tick();
        Assert.Equal(2, _starter.Started.Count);
    }

    [Fact]
    public void HostingOffStopsAndRemovesEveryServer()
    {
        using var pool = Pool();
        _starter.Started[0].SetReady();
        pool.Tick();
        Assert.Equal(2, _starter.Started.Count);

        pool.SetEnabled(false);
        Assert.All(_starter.Started, server => Assert.True(server.Terminated));
        pool.Tick();
        Assert.Empty(pool.Slots);
        Assert.All(_starter.Started, server => Assert.True(server.Disposed));

        Advance(pool, 120);
        Assert.Equal(2, _starter.Started.Count);
    }

    [Fact]
    public void FewerInstancesStopsTheHighest()
    {
        using var pool = Pool(instances: 3);
        foreach (var _ in Enumerable.Range(0, 3))
        {
            _starter.Started[^1].SetReady();
            pool.Tick();
        }

        Assert.Equal(3, _starter.Started.Count);
        pool.Configure(2, TimeSpan.FromSeconds(180));
        pool.Tick();
        Assert.Equal([false, false, true], _starter.Started.Select(server => server.Terminated));
        pool.Tick();
        Assert.Equal([1, 2], pool.Slots.Select(slot => slot.Instance));
    }

    [Fact]
    public void NumberedSlotsStopOnlyTheOnesLeftOut()
    {
        // Core-Launcher #27: the host names the slots to keep; one left out goes whatever its number, the rest keep running.
        using var pool = Pool(instances: 3);
        foreach (var _ in Enumerable.Range(0, 3))
        {
            _starter.Started[^1].SetReady();
            pool.Tick();
        }

        pool.Configure([2, 3, 5], TimeSpan.FromSeconds(180));
        pool.Tick();
        Assert.Equal([true, false, false, false], _starter.Started.Select(server => server.Terminated));
        Assert.Equal([2, 3, 5], pool.Slots.Select(slot => slot.Instance));
        Assert.Equal(5, _starter.Started[^1].Instance);
        Assert.Equal(3, pool.Instances);
    }

    [Fact]
    public void ServerReadyWaitsForTheMatchmakingSessionBeforeTheNextBoot()
    {
        _starter.Sessions = SessionCheck.Pending;
        using var pool = Pool();
        _time.Advance(TimeSpan.FromSeconds(15));
        _starter.Started[0].SetReady();
        pool.Tick();

        Assert.Equal([ServerState.Registering, ServerState.Waiting], pool.Slots.Select(slot => slot.State));
        Assert.Equal("almost ready, 0 s", pool.Slots[0].Note);
        Assert.Equal("waiting for Server 1 to be ready: servers start one at a time", pool.Slots[1].Note);
        var asked = _starter.Asked[^1];
        Assert.Equal(1, asked.Instance);
        Assert.Equal(_time.GetUtcNow() - TimeSpan.FromSeconds(15), asked.StartedAt);
        Assert.Equal([7777], asked.Ports);

        Advance(pool, 50);
        Assert.Single(_starter.Started);
        Assert.Equal(ServerState.Registering, pool.Slots[0].State);

        _starter.Sessions = SessionCheck.Listed;
        pool.Tick();
        Assert.Equal([ServerState.Ready, ServerState.Starting], pool.Slots.Select(slot => slot.State));
        Assert.Equal("UDP 7777", pool.Slots[0].Note);
        Assert.Equal(2, _starter.Started.Count);
        Assert.Contains(_log.Snapshot(), line => line.Contains("Server 1: ready after 65 s on UDP 7777 (matchmaking session registered 50 s after \"Server ready\")", StringComparison.Ordinal));
    }

    [Fact]
    public void ABackendWithoutASessionListingCountsServerReady()
    {
        _starter.Sessions = SessionCheck.Unsupported;
        using var pool = Pool(instances: 1);
        _starter.Started[0].SetReady();
        pool.Tick();

        Assert.Equal(ServerState.Ready, pool.Slots[0].State);
        Assert.Contains(_log.Snapshot(), line => line.Contains("the backend doesn't list matchmaking sessions", StringComparison.Ordinal));
    }

    [Fact]
    public void ASessionThatNeverShowsUpCountsAsReadyAfterTheSessionTimeout()
    {
        _starter.Sessions = SessionCheck.Pending;
        using var pool = Pool(readyTimeoutSeconds: 60);
        _starter.Started[0].SetReady();
        pool.Tick();

        // The ready timeout is only about "Server ready": a registering server isn't restarted by it.
        Advance(pool, (int)ServerPool.SessionTimeout.TotalSeconds - 1);
        Assert.Equal(ServerState.Registering, pool.Slots[0].State);
        Assert.False(_starter.Started[0].Terminated);
        Assert.Single(_starter.Started);

        Advance(pool, 1);
        Assert.Equal([ServerState.Ready, ServerState.Starting], pool.Slots.Select(slot => slot.State));
        Assert.Contains(_log.Snapshot(), line => line.Contains("no matchmaking session listed 180 s after \"Server ready\", counting it as ready anyway", StringComparison.Ordinal));
    }

    [Fact]
    public void AServerThatExitsWhileRegisteringIsRestarted()
    {
        _starter.Sessions = SessionCheck.Pending;
        using var pool = Pool(instances: 1);
        _starter.Started[0].SetReady();
        pool.Tick();

        _starter.Started[0].Exit(0xC0000005);
        pool.Tick();
        Assert.Equal(ServerState.Waiting, pool.Slots[0].State);
        Advance(pool, 5);
        Assert.Equal(2, _starter.Started.Count);
        Assert.Equal(ServerState.Starting, pool.Slots[0].State);
    }

    [Fact]
    public void ServersBootTogetherWhenThePcHasRoom()
    {
        // Core-Launcher #33: the second server started only once the first was ready.
        _starter.RoomFor = 2;
        using var pool = Pool(instances: 3);
        Advance(pool, 1);

        Assert.Equal([1, 2], _starter.Started.Select(server => server.Instance));
        Assert.Equal([ServerState.Starting, ServerState.Starting, ServerState.Waiting], pool.Slots.Select(slot => slot.State));
        Advance(pool, 30);
        Assert.Equal(2, _starter.Started.Count);
        Assert.Equal("waiting for Servers 1 and 2 to be ready: no room", pool.Slots[2].Note);

        // The second one is ready first: its place goes to the third, and the first boots on.
        _starter.Started[1].SetReady();
        pool.Tick();
        Assert.Equal([ServerState.Starting, ServerState.Ready, ServerState.Starting], pool.Slots.Select(slot => slot.State));
        Assert.DoesNotContain(_starter.Started, server => server.Terminated);
    }

    [Fact]
    public void AServerThatFailsBesideAnotherLeavesItAloneAndStartsAgainOnceItIsReady()
    {
        _starter.RoomFor = 2;
        using var pool = Pool();
        Advance(pool, 1);
        _starter.Started[1].Exit(0xC0000005);
        Advance(pool, 1);
        Assert.Equal([ServerState.Starting, ServerState.Waiting], pool.Slots.Select(slot => slot.State));
        Assert.StartsWith("next start in", pool.Slots[1].Note, StringComparison.Ordinal);

        Advance(pool, 60);
        Assert.Equal(2, _starter.Started.Count);
        Assert.Equal("waiting for Server 1 to be ready: its last start failed, so it starts alone", pool.Slots[1].Note);
        Assert.False(_starter.Started[0].Terminated);

        _starter.Started[0].SetReady();
        pool.Tick();
        Assert.Equal([1, 2, 2], _starter.Started.Select(server => server.Instance));
        Assert.Equal([ServerState.Ready, ServerState.Starting], pool.Slots.Select(slot => slot.State));
    }

    [Fact]
    public void AFirstServerThatKeepsFailingDoesNotHoldTheSecondBack()
    {
        _starter.RoomFor = 2;
        using var pool = Pool();
        _starter.Started[0].Exit(1);
        Advance(pool, 1);
        Assert.Equal([1, 2], _starter.Started.Select(server => server.Instance));
        _starter.Started[1].SetReady();
        Advance(pool, 10);
        Assert.Equal([1, 2, 1], _starter.Started.Select(server => server.Instance));
        Assert.False(_starter.Started[1].Terminated);
    }

    [Fact]
    public void ServersBootingTogetherShareTheReadyTimeout()
    {
        _starter.RoomFor = 2;
        using var pool = Pool(readyTimeoutSeconds: 180);

        // One second alone, then side by side: half the time counts for each, so no server is stopped for the company.
        Advance(pool, 1 + 300);
        Assert.DoesNotContain(_starter.Started, server => server.Terminated);

        // The second is ready: the first has the PC to itself and 29 of its 180 s left.
        _starter.Started[1].SetReady();
        pool.Tick();
        Advance(pool, 28);
        Assert.False(_starter.Started[0].Terminated);
        Advance(pool, 1);
        Assert.True(_starter.Started[0].Terminated);
        Assert.False(_starter.Started[1].Terminated);
    }

    [Theory]
    [InlineData(16, 8, 0, 1, true)] // the usual gaming PC: two together
    [InlineData(16, 8, 0, 2, false)]
    [InlineData(16, 8, 1, 1, false)] // the player's game needs its share
    [InlineData(16, 16, 1, 2, true)]
    [InlineData(64, 4, 0, 1, false)]
    [InlineData(64, 2, 3, 1, false)]
    [InlineData(6, 8, 0, 1, true)]
    [InlineData(5, 8, 0, 1, false)]
    [InlineData(7, 16, 0, 2, false)]
    [InlineData(8, 16, 0, 2, true)]
    public void RoomComesFromMemoryAndProcessors(int freeGigabytes, int processors, int games, int booting, bool room) =>
        Assert.Equal(room, BootRoom.Refusal(new PcResources((long)freeGigabytes << 30, processors, games), booting) is null);

    [Fact]
    public void ARefusalSaysWhatIsShort()
    {
        Assert.Equal("5.5 GB of memory is free, starting together needs 6 GB", BootRoom.Refusal(new PcResources(11L << 29, 8, 0), 1));
        Assert.Equal("with 8 processors and a game running, this PC starts one server at a time", BootRoom.Refusal(new PcResources(16L << 30, 8, 1), 1));
        Assert.Equal("with 8 processors, this PC starts 2 servers at a time", BootRoom.Refusal(new PcResources(16L << 30, 8, 0), 2));
        Assert.NotNull(BootRoom.Refusal(new PcResources(null, 32, 0), 1));
    }

    [Fact]
    public void ThisPcsMemoryIsRead()
    {
        var pc = PcResources.Read(games: 2);
        Assert.InRange(pc.FreeMemory ?? 0, 1, 1L << 50);
        Assert.Equal(Environment.ProcessorCount, pc.Processors);
        Assert.Equal(2, pc.Games);
    }

    [Fact]
    public void HomeNamesEveryBootingServer()
    {
        static ServerSlotView Slot(int instance, ServerState state) => new(instance, state, null, null, 0, [], "");
        Assert.Equal("Servers 1 and 3 are booting", MainViewModel.Booting([Slot(1, ServerState.Starting), Slot(2, ServerState.Registering), Slot(3, ServerState.Starting)]));
        Assert.Equal("Server 2 is almost ready", MainViewModel.Booting([Slot(1, ServerState.Ready), Slot(2, ServerState.Registering)]));
        Assert.Null(MainViewModel.Booting([Slot(1, ServerState.Ready), Slot(2, ServerState.Waiting)]));
        Assert.Equal("Servers 1, 2 and 3", ServerPool.Names([1, 2, 3]));
    }

    private sealed class FakeStarter : IServerStarter
    {
        public int RoomFor { get; set; }

        public string? BootBeside(int booting) => RoomFor == 0 ? "servers start one at a time" : booting < RoomFor ? null : "no room";

        public SessionCheck Sessions { get; set; } = SessionCheck.Listed;

        public List<(int Instance, DateTimeOffset StartedAt, int[] Ports)> Asked { get; } = [];

        public SessionCheck Session(int instance, DateTimeOffset startedAt, IReadOnlyList<int> ports)
        {
            Asked.Add((instance, startedAt, [.. ports]));
            return Sessions;
        }

        public List<FakeServer> Started { get; } = [];

        public string? Blocked { get; set; }

        public string? Failure { get; set; }

        public string? Hint { get; set; }

        public string? FailureHint(int instance) => Hint;

        public string? Folder { get; set; } = @"C:\Documents\15.00";

        public string? BuildFolder(int instance) => Folder;

        public string? Blocker() => Blocked;

        public Action? Starting { get; set; }

        public IServerInstance Start(int instance)
        {
            Starting?.Invoke();
            if (Failure is not null)
            {
                throw new InvalidOperationException(Failure);
            }

            var server = new FakeServer(instance, 1000 + Started.Count);
            Started.Add(server);
            return server;
        }
    }

    private sealed class FakeServer(int instance, int id) : IServerInstance
    {
        private readonly TaskCompletionSource<uint> _exited = new();
        private readonly TaskCompletionSource _ready = new();

        public int Instance { get; } = instance;

        public int Id { get; } = id;

        public string? LogProblem { get; set; }

        public long LogLines { get; set; }

        public TimeSpan ProcessorTime { get; set; }

        public bool Terminated { get; private set; }

        public bool Disposed { get; private set; }

        public Task<uint> Exited => _exited.Task;

        public Task Ready => _ready.Task;

        public Task Finished => _exited.Task;

        public void SetReady() => _ready.TrySetResult();

        public void Exit(uint code) => _exited.TrySetResult(code);

        public void Terminate()
        {
            Terminated = true;
            Exit(1);
        }

        public IReadOnlyList<int> UdpPorts() => Ready.IsCompleted ? [7776 + Instance] : [];

        public void Dispose() => Disposed = true;
    }
}
