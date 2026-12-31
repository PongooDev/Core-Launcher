using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher.Tests;

/// <summary>What a row of the Servers page says (<see cref="ServerTexts"/>).</summary>
public sealed class ServerTextsTests
{
    private static ServerSlotView Slot(ServerState state, string note = "", int restarts = 0, bool failed = false, bool held = false, bool recovering = false) =>
        new(1, state, 4020, null, restarts, [], note, held, failed, Recovering: recovering);

    [Fact]
    public void TheStateIsOneShortPhrase()
    {
        Assert.Equal("Ready", ServerTexts.State(Slot(ServerState.Ready), 0, true));
        Assert.Equal("In a match", ServerTexts.State(Slot(ServerState.Ready), 3, true));
        Assert.Equal("Starting", ServerTexts.State(Slot(ServerState.Starting), 0, true));
        Assert.Equal("Restarting", ServerTexts.State(Slot(ServerState.Starting, restarts: 1), 0, true));
        Assert.Equal("Restarting", ServerTexts.State(Slot(ServerState.Waiting, restarts: 1), 0, true));
        Assert.Equal("Restarting", ServerTexts.State(Slot(ServerState.Stopping), 0, true));
        Assert.Equal("Stopping", ServerTexts.State(Slot(ServerState.Stopping), 0, false));
        Assert.Equal("Almost ready", ServerTexts.State(Slot(ServerState.Registering), 0, true));
        Assert.Equal("Waiting", ServerTexts.State(Slot(ServerState.Waiting), 0, true));
        Assert.Equal("Stopped", ServerTexts.State(Slot(ServerState.Waiting, failed: true, held: true), 0, true));
        Assert.Equal("Didn't start", ServerTexts.State(Slot(ServerState.Waiting, restarts: 1, failed: true), 0, true));
        foreach (var state in new[] { ServerState.Waiting, ServerState.Starting, ServerState.Registering })
        {
            Assert.Equal("Crashed, restarting", ServerTexts.State(Slot(state, restarts: 1, failed: true, recovering: true), 0, true));
        }
    }

    [Fact]
    public void ARunningServerSaysThatItsBuildChangesWithTheNextStart()
    {
        Assert.Equal("Changes to Fortnite 16.00 when it restarts", ServerTexts.Note(Slot(ServerState.Ready), "Fortnite 16.00"));
        Assert.Equal("Next start in 5 s", ServerTexts.Note(Slot(ServerState.Waiting, "next start in 5 s"), "Fortnite 16.00"));
        Assert.StartsWith("A server still runs", ServerTexts.StillRuns(1, "Fortnite 16.00"));
        Assert.StartsWith("2 servers still run", ServerTexts.StillRuns(2, "Fortnite 16.00"));
    }

    [Fact]
    public void TheNoteIsOnlyThereWhenItAddsSomething()
    {
        Assert.Equal("", ServerTexts.Note(Slot(ServerState.Starting, "booting, 42 s")));
        Assert.Equal("", ServerTexts.Note(Slot(ServerState.Ready, "UDP 7777")));
        Assert.Equal("Next start in 5 s", ServerTexts.Note(Slot(ServerState.Waiting, "next start in 5 s")));
        Assert.Equal("Still starting, this PC is slow, 200 s", ServerTexts.Note(Slot(ServerState.Starting, "still starting, this PC is slow, 200 s")));
    }

    [Fact]
    public void ACrashIsCountedWithItsTimeAndWhatToTry()
    {
        var now = new DateTimeOffset(2026, 12, 31, 15, 0, 0, TimeSpan.FromHours(1));
        var crash = new GameCrash(new DateTimeOffset(2026, 12, 31, 13, 32, 0, TimeSpan.Zero), 3, TimeSpan.FromMinutes(5), false, CrashCause.Unknown, []);
        Assert.Equal("", ServerTexts.Crashes(0, null, now));
        Assert.Equal("Crashed at 14:32", ServerTexts.Crashes(1, crash, now));
        Assert.Equal("Crashed 3 times, last at 14:32. The PC ran out of memory. Close other programs or run fewer servers.", ServerTexts.Crashes(3, crash with { Cause = CrashCause.Memory }, now));
        Assert.Equal("Crashed 2 times, last on 31 December at 14:32", ServerTexts.Crashes(2, crash, now.AddDays(1)));
    }

    [Fact]
    public void ACrashLoopIsToldOnce()
    {
        var now = DateTimeOffset.Now;
        Assert.True(ServerTexts.TellsCrash(null, now));
        Assert.False(ServerTexts.TellsCrash(now, now.AddMinutes(2)));
        Assert.True(ServerTexts.TellsCrash(now, now + ServerTexts.CrashQuiet));
    }

    [Fact]
    public void MemoryIsShort()
    {
        Assert.Equal("", ServerTexts.Memory(0));
        Assert.Equal("300 MB", ServerTexts.Memory(300L << 20));
        Assert.Equal("2.5 GB", ServerTexts.Memory(5L << 29));
        Assert.True(ProcessMemory.WorkingSet(Environment.ProcessId) > 1 << 20);
    }
}
