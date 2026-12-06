using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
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

    [Theory]
    [InlineData(0, 100, 200, false)]
    [InlineData(100, 100, 200, true)]
    [InlineData(95, 100, 200, true)]
    [InlineData(0, 100, 105, true)]
    public void TheEndIsTheLastLineWithAFewPixelsOfSlack(double offset, double viewport, double extent, bool atEnd)
    {
        Assert.Equal(atEnd, LogView.AtEnd(offset, viewport, extent));
    }

    [Fact]
    public void ScrollingUpOffersJumpToNewestUntilItIsUsed()
    {
        Exception? failure = null;
        using var finished = new ManualResetEventSlim();
        var ui = new Thread(() =>
        {
            try
            {
                using var channel = new LogChannel("Test");
                channel.Write(string.Join('\n', Enumerable.Range(1, 200).Select(number => $"line {number}")));
                var view = new LogView { Channel = channel };
                view.FlushNow();

                var host = new Grid { Width = 300, Height = 120 };
                host.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/CoreLauncher;component/Theme.xaml", UriKind.Relative),
                });
                host.Children.Add(view);
                host.Measure(new Size(300, 120));
                host.Arrange(new Rect(0, 0, 300, 120));
                host.UpdateLayout();

                var scroller = Descendants<ScrollViewer>(view).First();
                scroller.ScrollToEnd();
                host.UpdateLayout();
                Assert.False(view.JumpShown);

                scroller.ScrollToHome();
                host.UpdateLayout();
                Assert.True(view.JumpShown);

                var jump = Descendants<Button>(view).First(button => Equals(button.Content, "Jump to newest"));
                jump.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                host.UpdateLayout();
                Assert.False(view.JumpShown);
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

    [Fact]
    public void AnEmptyLogSaysSoAndAFilterWithNoMatchesSaysThat()
    {
        Exception? failure = null;
        using var finished = new ManualResetEventSlim();
        var ui = new Thread(() =>
        {
            try
            {
                using var channel = new LogChannel("Test");
                var view = new LogView { Channel = channel };
                view.FlushNow();
                Assert.True(view.EmptyShown);
                Assert.Equal("Nothing in this log yet.", view.EmptyText);

                channel.Write("Server ready");
                view.FlushNow();
                Assert.False(view.EmptyShown);

                view.Filter = "drop";
                Assert.True(view.EmptyShown);
                Assert.Equal("No lines match \u201Cdrop\u201D.", view.EmptyText);

                view.Filter = "";
                Assert.False(view.EmptyShown);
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

    [Fact]
    public void ALongLogShowsItsScrollBar()
    {
        Exception? failure = null;
        using var finished = new ManualResetEventSlim();
        var ui = new Thread(() =>
        {
            try
            {
                using var channel = new LogChannel("Test");
                channel.Write(string.Join('\n', Enumerable.Range(1, 200).Select(number => $"line {number}")));
                var view = new LogView { Channel = channel };
                view.FlushNow();

                // The app's implicit TextBox template, in a host that carries it without an Application instance.
                var host = new Grid { Width = 300, Height = 120 };
                host.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/CoreLauncher;component/Theme.xaml", UriKind.Relative),
                });
                host.Children.Add(view);
                host.Measure(new Size(300, 120));
                host.Arrange(new Rect(0, 0, 300, 120));
                host.UpdateLayout();

                var scroller = Descendants<ScrollViewer>(view).First();
                Assert.True(scroller.ExtentHeight > scroller.ViewportHeight, $"extent {scroller.ExtentHeight}, viewport {scroller.ViewportHeight}");
                Assert.Equal(Visibility.Visible, scroller.ComputedVerticalScrollBarVisibility);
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

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); ++index)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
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
