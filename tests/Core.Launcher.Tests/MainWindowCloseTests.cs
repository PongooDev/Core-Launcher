using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>
/// The one STA window test (a second test that made its own WPF Application would inherit the first test's dead one).
/// Core-Launcher #29: closing the launcher showed "Cannot set Visibility to Visible or call Show, ShowDialog, Close,
/// or WindowInteropHelper.EnsureHandle while a Window is closing." OnClosing cancels the first close, shuts the host
/// down, then closes again — and when the host has nothing to stop, DisposeAsync finishes synchronously, so that second
/// Close() ran while the Closing event was still on the stack and WPF threw it. It also checks the window's saved
/// preferences: a saved maximized window opens maximized, and Wrap lines is saved when it is toggled.
/// </summary>
public sealed class MainWindowCloseTests
{
    [Fact]
    public void TheMainWindowOpensWithItsSavedStateAndClosesWithoutAClosingError()
    {
        Exception? failure = null;
        var errors = new List<Exception>();
        var closed = false;
        using var finished = new ManualResetEventSlim();
        var ui = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                Dispatcher.CurrentDispatcher.UnhandledException += (_, e) =>
                {
                    e.Handled = true;
                    errors.Add(e.Exception);
                };

                var app = Application.Current ?? new Application();
                if (!app.Resources.Contains("GoodBrush"))
                {
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("/CoreLauncher;component/Theme.xaml", UriKind.Relative),
                    });
                }

                using var folder = new TempFolder();
                var paths = new LauncherPaths(folder.Combine("Launcher"));
                var host = new LauncherHost(paths);
                var saved = SettingsStore.Clone(host.Settings);
                saved.WindowWidth = 1100;
                saved.WindowHeight = 720;
                saved.WindowMaximized = true;
                host.SaveSettings(saved);

                var model = new MainViewModel(host);
                var window = new MainWindow(model);
                Assert.Equal(WindowState.Maximized, window.WindowState);

                model.LogWrap = true;
                Assert.True(host.Settings.WrapLogLines);
                Assert.True(new SettingsStore(paths.Settings).Load().WrapLogLines);
                model.LogWrap = false;
                Assert.False(host.Settings.WrapLogLines);

                // Unsaved settings: staying keeps the page and checks its nav item again, for the nav and for closing.
                var asked = 0;
                var choice = UnsavedChoice.Stay;
                model.AskUnsaved = () =>
                {
                    ++asked;
                    return choice;
                };
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(1100, 720));
                content.Arrange(new Rect(0, 0, 1100, 720));
                content.UpdateLayout();
                // Only Home is made with the window.
                Assert.Single(Descendants<HomePage>(content));
                Assert.Empty(Descendants<SettingsPage>(content));
                Assert.Empty(Descendants<ServersPage>(content));
                CheckTheTail();
                var nav = Descendants<RadioButton>(content).ToList();
                var (logs, settings) = (nav.First(button => button.Content as string == "Logs"), nav.First(button => button.Content as string == "Settings"));
                settings.IsChecked = true;
                Assert.Equal(LauncherPage.Settings, model.CurrentPage);
                for (var tab = 0; tab <= 5; ++tab)
                {
                    model.Settings!.SelectedTab = tab;
                    content.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                }

                Assert.False(model.Settings!.HasUnsavedChanges, "showing the page changed a setting");
                model.Settings.ResetOnRelease = true;
                logs.IsChecked = true;
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Assert.Equal((1, LauncherPage.Settings), (asked, model.CurrentPage));
                Assert.True(settings.IsChecked);
                Assert.False(logs.IsChecked);
                Assert.True(model.Settings.ResetOnRelease);

                window.Close();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Assert.Equal(2, asked);
                Assert.True(window.IsEnabled, "staying must not stop the launcher");

                choice = UnsavedChoice.Discard;
                logs.IsChecked = true;
                Assert.Equal((3, LauncherPage.Logs), (asked, model.CurrentPage));
                Assert.False(host.Settings.ResetOnRelease);

                CheckNothingCoversTheButtons(window, model, content);

                var frame = new DispatcherFrame();
                window.Closed += (_, _) =>
                {
                    closed = true;
                    frame.Continue = false;
                };

                var giveUp = new DispatcherTimer(TimeSpan.FromSeconds(20), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
                giveUp.Start();

                window.Close();
                Dispatcher.PushFrame(frame);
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

        Assert.True(finished.Wait(TimeSpan.FromSeconds(120), TestContext.Current.CancellationToken), "the UI thread did not finish");
        Assert.Null(failure);
        Assert.DoesNotContain(errors, error => error.Message.Contains("while a Window is closing"));
        Assert.True(closed, "the launcher did not close");
        Assert.Empty(errors);
    }

    /// <summary>With an update waiting and a long name, no button of the smallest usual window lies on another, and Corey makes room when nothing may move.</summary>
    private static void CheckNothingCoversTheButtons(MainWindow window, MainViewModel model, FrameworkElement content)
    {
        void Settle(double width, double height)
        {
            content.Measure(new Size(width, height));
            content.Arrange(new Rect(0, 0, width, height));
            content.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        var corey = (LiveCorey)window.Parts.Corey;
        window.Parts.Look.Change(look => look.Animations = false);
        model.SetMinimized(true); // Its refresh would take the update away again.
        model.PlayerName = "WWWWWWWWWWWWWWWWWWWWWWWW";
        // A refresh of the host's own (the https check after Settings closed) may still come and take the update away.
        void Offer() => (model.HasUpdate, model.UpdateText, model.UpdateTip) = (true, "Core Launcher v10.10.10 is available on GitHub.", "All of it");
        Offer();
        Settle(1060, 595);
        Offer();
        Settle(1060, 595);
        Assert.Contains(Descendants<Button>(content), button => Equals(button.ToolTip, model.UpdateTip) && button.ActualWidth > 100);
        foreach (var page in new[] { LauncherPage.Home, LauncherPage.Servers, LauncherPage.Islands, LauncherPage.Profile, LauncherPage.Logs, LauncherPage.Corey })
        {
            model.CurrentPage = page;
            Settle(1180, 820);
            corey.Clock.Skip(1100);
            Offer();
            Settle(1060, 595);
            corey.Clock.Skip(1100);
            var buttons = Descendants<Button>(content).Where(IsShown).Select(button => (button, Box: button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize)))).ToList();
            foreach (var (button, box) in buttons.Where(one => one.Box.Top < 56))
            {
                var over = buttons.FirstOrDefault(other => other.button != button && Rect.Intersect(other.Box, box) is { Width: > 1, Height: > 1 });
                Assert.True(over.button is null, $"{page}: buttons at {box} and {over.Box}");
            }

            var update = Descendants<TextBlock>(Descendants<Button>(content).First(button => button.Name == "UpdateButton")).First();
            Assert.True(update.ActualWidth > 80 && update.ActualHeight > 25, $"{page}: the update's text is {update.RenderSize}");
        }

        CheckWaitingNewsIsTold(window, model, corey);

        // His places are drawn by lot, so many times: the same page in a smaller window, standing and on his way.
        Assert.True(corey.Shown);
        foreach (var animated in new[] { false, true })
        {
            window.Parts.Look.Change(look => look.Animations = animated);
            for (var round = 0; round < 60; ++round)
            {
                model.CurrentPage = LauncherPage.Home + round % 6;
                Settle(1180, 820);
                corey.Clock.Skip(3100);
                if (animated)
                {
                    // To the window's edge, the longest way there is.
                    corey.LetGoForPicture(new Point(230 + round * 15, 818));
                    corey.Clock.Skip(2000);
                }

                corey.WalkForPicture();
                corey.Clock.Skip(150);
                Settle(1060, 595);
                corey.Clock.Skip(1100);
                // In the air he takes no click.
                Assert.False(corey.View.IsHitTestVisible && corey.Covers() is not null,
                    $"{model.CurrentPage}, animations {animated}, round {round}: Corey at {corey.View.Foot} covers {corey.Covers()}");
            }
        }

        window.Parts.Look.Change(look => look.Animations = false);
        model.HasUpdate = false;

        bool IsShown(FrameworkElement element)
        {
            for (DependencyObject? at = element; at is not null && at != content; at = VisualTreeHelper.GetParent(at))
            {
                if (at is UIElement { Visibility: not Visibility.Visible })
                {
                    return false;
                }
            }

            return element.ActualWidth > 0;
        }
    }

    /// <summary>With animations off too, what happened while nobody looked is told once somebody does, one after the other.</summary>
    private static void CheckWaitingNewsIsTold(MainWindow window, MainViewModel model, LiveCorey corey)
    {
        model.CurrentPage = LauncherPage.Home;
        window.UpdateLayout();
        ((FrameworkElement)window.Content).UpdateLayout();
        corey.Clock.Skip(20_000);
        window.Parts.Activity.SetMinimized(true);
        corey.Tell(CoreyNews.StreakGrew, "4");
        corey.Tell(CoreyNews.StreakLost, "9");
        Assert.False(corey.Bubble.Showing);
        window.Parts.Activity.SetMinimized(false);
        var told = new List<string>();
        for (var step = 0; step < 300; ++step)
        {
            corey.Clock.Skip(200);
            if (corey.Bubble.Showing && told.LastOrDefault() != corey.Bubble.Text)
            {
                told.Add(corey.Bubble.Text);
            }
        }

        Assert.Equal(["4 days in a row!", "That was a good 9 day streak. Next one starts with your next game!"], told.Where(words => !words.StartsWith("New outfit"))); // Today may have an outfit of its own.
    }

    private static void CheckTheTail()
    {
        var rows = Enumerable.Range(0, 4).Select(_ => new Border { Height = 20 }).ToArray();
        var tail = new TailPanel();
        Array.ForEach(rows, row => tail.Children.Add(row));
        tail.Measure(new Size(100, 50));
        tail.Arrange(new Rect(0, 0, 100, 50));
        Assert.Equal(40, tail.DesiredSize.Height);
        Assert.Equal([true, true, false, false], rows.Select(row => VisualTreeHelper.GetOffset(row).Y < 0));
        Assert.Equal((0, 20), (VisualTreeHelper.GetOffset(rows[2]).Y, VisualTreeHelper.GetOffset(rows[3]).Y));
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
