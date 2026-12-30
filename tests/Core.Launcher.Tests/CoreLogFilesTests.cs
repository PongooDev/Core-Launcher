using System.Text;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Native;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

public sealed class CoreLogFilesTests
{
    [Fact]
    public void CollectKeepsAnOlderLogWithTheSameProcessId()
    {
        using var folder = new TempFolder();
        var logs = folder.Combine("Logs", "Core");
        Directory.CreateDirectory(logs);
        var older = Path.Combine(logs, "Server_log_1234.txt");
        File.WriteAllText(older, "old match");
        File.SetLastWriteTime(older, new DateTime(2026, 12, 1, 18, 30, 5));
        var fresh = folder.Combine("Server_log_1234.txt");
        File.WriteAllText(fresh, "new match");

        var moved = CoreLogFiles.Collect(fresh, logs);

        Assert.Equal(older, moved);
        Assert.Equal("new match", File.ReadAllText(older));
        Assert.Equal("old match", File.ReadAllText(Path.Combine(logs, "Server_log_1234.20261201-183005.txt")));
        Assert.False(File.Exists(fresh));
    }

    [Fact]
    public void PruneKeepsTheNewestAndRecentLogs()
    {
        using var folder = new TempFolder();
        var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        for (var index = 0; index < CoreLogFiles.KeptAlways + 20; ++index)
        {
            var path = folder.Combine($"Server_log_{index}.txt");
            File.WriteAllText(path, "x");
            // 0..119 hours old: the first 100 stay by count, the rest by age (all younger than 7 days).
            File.SetLastWriteTimeUtc(path, now - TimeSpan.FromHours(index));
        }

        var stale = folder.Combine("Server_log_old.txt");
        File.WriteAllText(stale, "x");
        File.SetLastWriteTimeUtc(stale, now - TimeSpan.FromDays(8));

        CoreLogFiles.Prune(folder.Path, now);

        Assert.Equal(CoreLogFiles.KeptAlways + 20, Directory.GetFiles(folder.Path).Length);
        Assert.False(File.Exists(stale));
    }

    [Fact]
    public void CollectOrphansMovesOnlyLogsOfExitedProcesses()
    {
        using var folder = new TempFolder();
        var build = folder.Combine("Win64");
        var logs = folder.Combine("Logs", "Core");
        Directory.CreateDirectory(build);
        var now = DateTime.UtcNow;
        string Log(string name, TimeSpan age)
        {
            var path = Path.Combine(build, name);
            File.WriteAllText(path, name);
            File.SetLastWriteTimeUtc(path, now - age);
            return path;
        }

        Log("Server_log_100.txt", TimeSpan.FromHours(1));
        Log("Redirect_log_100.txt", TimeSpan.FromHours(1));
        var running = Log("Server_log_200.txt", TimeSpan.FromHours(1));
        var recent = Log("Server_log_300.txt", TimeSpan.FromSeconds(5));
        var other = Log("Other_log_400.txt", TimeSpan.FromHours(1));

        var moved = CoreLogFiles.CollectOrphans(build, logs, now, pid => pid == 200);

        Assert.Equal(2, moved);
        Assert.True(File.Exists(Path.Combine(logs, "Server_log_100.txt")));
        Assert.True(File.Exists(Path.Combine(logs, "Redirect_log_100.txt")));
        Assert.True(File.Exists(running));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void ReadMergedInterleavesByTimestampAndKeepsEveryLine()
    {
        using var folder = new TempFolder();
        var server = folder.Combine("Server_log_1.txt");
        var redirect = folder.Combine("Redirect_log_1.txt");
        var serverLines = Enumerable.Range(0, 6000).Select(index => $"[23:59:{index / 1000 + 50:00}.{index % 1000:000}] [Info] line {index}").ToList();
        serverLines.Add("[00:00:01.000] [Info] after midnight");
        serverLines.Add("continuation without a timestamp");
        File.WriteAllText(server, string.Join("\r\n", serverLines) + "\r\n", new UTF8Encoding(true));
        File.WriteAllText(redirect, "[23:59:50.500] [Info] Redirect: one\n[00:00:00.500] [Info] Redirect: two\n");

        // The server still holds its log open without shared write, as CoreV2 does.
        using (new FileStream(server, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var merged = CoreLogFiles.ReadMerged([new LogSource("[Server] ", server), new LogSource("[Redirect] ", redirect)])!;

            Assert.Equal(6004, merged.Count);
            Assert.Equal("[Server] [23:59:50.000] [Info] line 0", merged[0]);
            Assert.Equal("[Redirect] [23:59:50.500] [Info] Redirect: one", merged[501]);
            Assert.Equal("[Redirect] [00:00:00.500] [Info] Redirect: two", merged[^3]);
            Assert.Equal("[Server] [00:00:01.000] [Info] after midnight", merged[^2]);
            Assert.Equal("[Server] continuation without a timestamp", merged[^1]);
        }
    }

    [Fact]
    public void ReadAllGivesTheCompleteLogBeyondTheTabsLines()
    {
        using var folder = new TempFolder();
        var server = folder.Combine("Server_log_1.txt");
        File.WriteAllLines(server, Enumerable.Range(0, 7000).Select(index => $"[10:00:00.000] [Info] line {index}"));
        using var channel = new LogChannel("Server 1");
        for (var index = 0; index < 7000; ++index)
        {
            channel.Write($"[10:00:00.000] [Info] line {index}");
        }

        Assert.Equal(5000, channel.Snapshot().Count);
        Assert.Equal(5000, channel.ReadAll().Count);

        channel.Sources = [new LogSource("", server)];
        Assert.Equal(7000, channel.ReadAll().Count);

        // A file the tab's process no longer has (moved, deleted) falls back to the tab's lines.
        channel.Sources = [new LogSource("", folder.Combine("gone.txt"))];
        Assert.Equal(5000, channel.ReadAll().Count);
    }

    [Fact]
    public void ReadAllOfAMirroredChannelReadsItsFile()
    {
        using var folder = new TempFolder();
        using var channel = new LogChannel("Launcher", folder.Combine("Launcher.log"));
        for (var index = 0; index < 6000; ++index)
        {
            channel.Write($"line {index}");
        }

        var all = channel.ReadAll();
        Assert.Equal(6000, all.Count);
        Assert.Equal("line 5999", all[^1]);
    }

    [Fact]
    public void ReplaceSourcesLeavesANewerProcessesSources()
    {
        using var channel = new LogChannel("Server 1");
        IReadOnlyList<LogSource> first = [new LogSource("", "a")];
        IReadOnlyList<LogSource> second = [new LogSource("", "b")];
        channel.Sources = first;
        channel.Sources = second;

        channel.ReplaceSources(first, [new LogSource("", "moved a")]);

        Assert.Same(second, channel.Sources);
    }

    [Fact]
    public async Task AServerWhoseLogNeverComesSaysSoAndOneThatHasItDoesNot()
    {
        using var folder = new TempFolder();
        using var job = new JobObject();
        var dll = Path.Combine(Environment.SystemDirectory, "msftedit.dll");
        var build = new BuildSettings { Path = folder.Path, Executable = "Game.exe" };
        var directory = Path.GetDirectoryName(build.ExecutablePath)!;
        Directory.CreateDirectory(directory);
        var log = new LogChannel("Launcher");

        // Only the test turns it, so a busy PC can't run out the time a log has. Not 0: that is "not loaded yet".
        var clock = 1L;
        RunningGame Run(string command = "ping -n 300 127.0.0.1 >nul")
        {
            var process = GameProcess.Start(new GameLaunch(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c " + command, [dll], true), job);
            return new RunningGame(new GameStart("Server 1", build, [DllRole.Server], "", true, new LogChannel("Server 1")), process, [(DllRole.Server, dll)],
                new LauncherPaths(folder.Combine("Data")), log, () => Interlocked.Read(ref clock), folder.Combine("Fallback"));
        }

        void Later() => Interlocked.Add(ref clock, (long)RunningGame.LogTimeout.TotalMilliseconds);

        int Loaded() => log.Snapshot().Count(line => line.Contains("msftedit.dll is loaded", StringComparison.Ordinal));

        // The limit only ends a run that would never finish.
        async Task Until(Func<bool> condition)
        {
            for (var wait = 0; wait < 1200 && !condition(); ++wait)
            {
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }

            Assert.True(condition());
        }

        using (var silent = Run())
        {
            await Until(() => Loaded() == 1);
            Assert.Null(silent.LogProblem);
            await Until(() =>
            {
                Later();
                return silent.LogProblem is not null;
            });
            Assert.Contains(directory, silent.LogProblem);
            Assert.Single(log.Snapshot(), line => line.Contains("Core hasn't written its log", StringComparison.Ordinal));
            silent.Terminate();
            await silent.Finished;
        }

        // Core's second place for its log, which the launcher follows from its first line on.
        Directory.CreateDirectory(folder.Combine("Fallback"));
        using (var elsewhere = Run())
        {
            var name = CoreDlls.LogFileName(DllRole.Server, elsewhere.Id);
            File.WriteAllText(folder.Combine("Fallback", name), "Server ready\n");
            await elsewhere.Ready.WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
            Assert.Null(elsewhere.LogProblem);
            elsewhere.Terminate();
            await elsewhere.Finished;
            Assert.Equal("Server ready\n", File.ReadAllText(folder.Combine("Data", "Logs", "Core", name)));
        }

        var before = Loaded();
        using var writing = Run();
        var written = Path.Combine(directory, CoreDlls.LogFileName(DllRole.Server, writing.Id));
        File.WriteAllText(written, "Core V2 starting\n");
        await Until(() => writing.LogLines == 1 && Loaded() > before);
        Later();
        File.AppendAllText(written, "And still there\n");
        await Until(() => writing.LogLines == 2);
        Assert.Null(writing.LogProblem);
        writing.Terminate();
        await writing.Finished;
    }

    [Fact]
    public async Task AWorkingProcesssTimeIsCounted()
    {
        // It has to work: one that only waits may honestly have used none.
        using var job = new JobObject();
        using var busy = GameProcess.Start(new GameLaunch(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c for /l %i in (1,0,2) do @rem", [], true), job);
        while (busy.ProcessorTime == TimeSpan.Zero)
        {
            Assert.False(busy.Exited.IsCompleted);
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        busy.Terminate();
        await busy.Exited;
    }

    [Fact]
    public void AnOlderLogInTheSecondPlaceIsAnotherProcesssAndOneAlreadyThereStays()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("Server_log_1234.txt");
        File.WriteAllText(path, "Server ready");
        var written = File.GetLastWriteTimeUtc(path);
        Assert.Equal(path, CoreLogFiles.Fallback(folder.Path, "Server_log_1234.txt", written));
        Assert.Null(CoreLogFiles.Fallback(folder.Path, "Server_log_1234.txt", written + TimeSpan.FromMinutes(1)));
        Assert.Null(CoreLogFiles.Fallback(folder.Path, "Server_log_1.txt", written));

        Assert.Equal(path, CoreLogFiles.Collect(path, folder.Path));
        Assert.Equal([path], Directory.GetFiles(folder.Path));
    }
}
