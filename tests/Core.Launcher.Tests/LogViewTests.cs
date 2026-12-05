using Core.Launcher.Hosting.Logging;

namespace Core.Launcher.Tests;

/// <summary>
/// Log lines arrive on the launcher's own threads (a server pool timer, the backend's pipe), not the UI thread. The
/// view's filter must therefore never be read from the dependency property there: v1.4.0 did, and every server log
/// line threw "The calling thread cannot access this object because a different thread owns it" and took the app
/// down.
/// </summary>
public sealed class LogViewTests
{
    [Fact]
    public void LinesWrittenFromAnotherThreadAreFilteredWithoutTouchingTheUiThread()
    {
        Exception? failure = null;
        using var finished = new ManualResetEventSlim();
        var ui = new Thread(() =>
        {
            try
            {
                using var channel = new LogChannel("Test");
                var view = new LogView { Channel = channel, Filter = "keep" };

                var writer = new Thread(() => channel.Write("drop this\nkeep this"));
                writer.Start();
                writer.Join();

                Assert.Equal(2, channel.Snapshot().Count);
                Assert.Equal("keep", view.Filter);
            }
            catch (Exception error)
            {
                failure = error;
            }
            finally
            {
                finished.Set();
            }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();

        Assert.True(finished.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken), "the UI thread did not finish");
        Assert.Null(failure);
    }
}
