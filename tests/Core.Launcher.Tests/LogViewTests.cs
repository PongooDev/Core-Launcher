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
        RunOnUi(() =>
        {
            using var channel = new LogChannel("Test");
            channel.Write(string.Join('\n', Enumerable.Range(1, 200).Select(number => $"line {number}")));
            var view = new LogView { Channel = channel };
            view.FlushNow();

            var host = Hosted(view);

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
        });
    }

    [Fact]
    public void AnEmptyLogSaysSoAndAFilterWithNoMatchesSaysThat()
    {
        RunOnUi(() =>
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
        });
    }

    [Fact]
    public void ALongLogShowsItsScrollBar()
    {
        RunOnUi(() =>
        {
            using var channel = new LogChannel("Test");
            channel.Write(string.Join('\n', Enumerable.Range(1, 200).Select(number => $"line {number}")));
            var view = new LogView { Channel = channel };
            view.FlushNow();

            Hosted(view);

            var scroller = Descendants<ScrollViewer>(view).First();
            Assert.True(scroller.ExtentHeight > scroller.ViewportHeight, $"extent {scroller.ExtentHeight}, viewport {scroller.ViewportHeight}");
            Assert.Equal(Visibility.Visible, scroller.ComputedVerticalScrollBarVisibility);
        });
    }

    [Fact]
    public void LinesWrittenFromAnotherThreadAreFilteredWithoutTouchingTheUiThread()
    {
        RunOnUi(() =>
        {
            using var channel = new LogChannel("Test");
            channel.Write("an old keep this\nand an old drop this");
            var view = new LogView { Channel = channel, Filter = "keep" };

            var writer = new Thread(() => channel.Write("drop this\nkeep this\nKEEP THIS TOO"));
            writer.Start();
            writer.Join();

            view.FlushNow();
            Assert.Equal($"an old keep this{Environment.NewLine}keep this{Environment.NewLine}KEEP THIS TOO{Environment.NewLine}", view.ShownText);
        });
    }

    /// <summary>The app's implicit TextBox template, in a host that carries it without an Application instance.</summary>
    private static Grid Hosted(LogView view, double width = 300, double height = 120)
    {
        var host = new Grid { Width = width, Height = height };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/CoreLauncher;component/Theme.xaml", UriKind.Relative),
        });
        host.Children.Add(view);
        host.Measure(new Size(width, height));
        host.Arrange(new Rect(0, 0, width, height));
        host.UpdateLayout();
        return host;
    }

    /// <summary>Runs a WPF test on its own STA thread, carrying any failure back to the test runner.</summary>
    private static void RunOnUi(Action test)
    {
        Exception? failure = null;
        using var finished = new ManualResetEventSlim();
        var ui = new Thread(() =>
        {
            try
            {
                test();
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

        Assert.True(finished.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "the UI thread did not finish");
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
}
