using System.Windows;
using System.Windows.Threading;
using Core.Launcher.Hosting;

namespace Core.Launcher.Tests;

/// <summary>
/// Core-Launcher #29: closing the launcher showed "Cannot set Visibility to Visible or call Show, ShowDialog, Close,
/// or WindowInteropHelper.EnsureHandle while a Window is closing." OnClosing cancels the first close, shuts the host
/// down, then closes again — and when the host has nothing to stop, DisposeAsync finishes synchronously, so that second
/// Close() ran while the Closing event was still on the stack and WPF threw it.
/// </summary>
public sealed class MainWindowCloseTests
{
    [Fact]
    public void ClosingAnIdleLauncherClosesItWithoutAClosingError()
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
                var host = new LauncherHost(new LauncherPaths(folder.Combine("Launcher")));
                var window = new MainWindow(new MainViewModel(host));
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
