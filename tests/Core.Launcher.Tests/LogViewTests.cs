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
    [Theory]
    [InlineData("drop this", "", true)]
    [InlineData("keep this", "keep", true)]
    [InlineData("KEEP THIS", "keep", true)]
    [InlineData("drop this", "keep", false)]
    public void TheFilterMatchesCaseInsensitively(string line, string filter, bool expected)
    {
        Assert.Equal(expected, LogView.Matches(line, filter));
    }

    [Fact]
    public void LinesWrittenFromAnotherThreadAreFilteredWithoutTouchingTheUiThread()
    {
        Exception? failure = null;
        var writerFailure = (Exception?)null;
        using var finished = new ManualResetEventSlim();
        var ui = new Thread(() =>
        {
            try
            {
                using var channel = new LogChannel("Test");
                channel.Write("an old keep this\nand an old drop this");
                var view = new LogView { Channel = channel, Filter = "keep" };

                var writer = new Thread(() =>
                {
                    try
                    {
                        channel.Write("drop this\nkeep this\nKEEP THIS TOO");
                    }
                    catch (Exception error)
                    {
                        writerFailure = error;
                    }
                });
                writer.Start();
                writer.Join();

                view.FlushNow();
                Assert.Equal($"an old keep this{Environment.NewLine}keep this{Environment.NewLine}KEEP THIS TOO{Environment.NewLine}", view.ShownText);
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
        Assert.Null(writerFailure);
        Assert.Null(failure);
    }
}
