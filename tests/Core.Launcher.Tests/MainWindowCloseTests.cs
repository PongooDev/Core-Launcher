using System.Windows;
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

        Assert.True(finished.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "the UI thread did not finish");
        Assert.Null(failure);
        Assert.DoesNotContain(errors, error => error.Message.Contains("while a Window is closing"));
        Assert.True(closed, "the launcher did not close");
        Assert.Empty(errors);
    }
}
