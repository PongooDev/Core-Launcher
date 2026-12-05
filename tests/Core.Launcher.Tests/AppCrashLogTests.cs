using Core.Launcher.Hosting;

namespace Core.Launcher.Tests;

/// <summary>
/// A crash on a background thread (the server pool's timer, the backend's pipe) never reaches the dispatcher's
/// handler. v1.4.0 died on one and left Launcher.log empty, so the only trace was the Windows event log.
/// </summary>
public sealed class AppCrashLogTests
{
    [Fact]
    public async Task ABackgroundThreadCrashIsWrittenToTheLauncherLog()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        await using var host = new LauncherHost(paths);

        App.LogBackgroundCrash(host, new InvalidOperationException("boom"));

        Assert.Contains(host.Log.Snapshot(), line => line.Contains("Unhandled on a background thread") && line.Contains("InvalidOperationException: boom"));

        // The channel holds the file open for writing, so open it the way a log reader has to.
        using var stream = new FileStream(Path.Combine(paths.Logs, "Launcher.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var written = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Unhandled on a background thread", written);
    }

    [Fact]
    public void ItDoesNotThrowBeforeTheHostExists()
    {
        App.LogBackgroundCrash(null, new InvalidOperationException("boom"));
    }
}
