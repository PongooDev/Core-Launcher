using System.Windows;
using System.Windows.Threading;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>
/// Not a check: draws every page to PNGs with sample data, without a window, host, backend, server or game. Runs only when
/// CORE_PICTURES names a folder, and alone (<c>-class Core.Launcher.Tests.PagePictures</c>), as WPF allows one Application a
/// process.
/// </summary>
public sealed class PagePictures
{
    [Fact]
    public void DrawEveryPage() => Draw((window, model, target) =>
    {
        if (Environment.GetEnvironmentVariable("CORE_PICTURES_ONLY") is "servers")
        {
            Snapshots.WriteCrashes(window, model, target);
            return;
        }

        Snapshots.WriteSeasons(target);
        if (Environment.GetEnvironmentVariable("CORE_PICTURES_ONLY") is "home")
        {
            Snapshots.WriteThemes(window, model, target);
            Snapshots.WriteCards(window, model, target);
            Snapshots.WriteHelp(window, model, (FrameworkElement)window.Content, target);
            return;
        }

        if (Environment.GetEnvironmentVariable("CORE_PICTURES_ONLY") is not "corey")
        {
            Snapshots.Write(window, model, target, hostingPreview: true);
            Snapshots.WriteThemes(window, model, target);
            CheckDialogWindow();
        }

        Snapshots.WriteCorey(window, model, target);
        Snapshots.WriteCards(window, model, target);
    });

    /// <summary>Sets up the sample launcher and lets <paramref name="draw"/> make its pictures of it.</summary>
    internal static void Draw(Action<MainWindow, MainViewModel, string> draw)
    {
        var target = Environment.GetEnvironmentVariable("CORE_PICTURES");
        Assert.SkipWhen(string.IsNullOrEmpty(target), "CORE_PICTURES isn't set");
        Exception? failure = null;
        var ui = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                var app = new Application();
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/CoreLauncher;component/Theme.xaml", UriKind.Relative) });
                using var folder = new TempFolder();
                var host = new LauncherHost(new LauncherPaths(folder.Combine("Launcher")));
                var build = Directory.CreateDirectory(folder.Combine("Fortnite")).FullName;
                var settings = SettingsStore.Clone(host.Settings);
                settings.PlayerName = "Player";
                settings.Builds = [new BuildSettings { Name = "Fortnite 14.60", Path = build, Changelist = 14786821, ClientDlls = [DllRole.Redirect, DllRole.Client], ServerDlls = [DllRole.Redirect, DllRole.Server] }, new BuildSettings { Name = "Fortnite 12.41", Path = build, Changelist = 12905909 }, new BuildSettings { Name = "Fortnite 7.40", Path = build, Changelist = 5046157 }];
                settings.SelectedBuild = "Fortnite 14.60";
                var exe = settings.Builds[0].ExecutablePath;
                Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
                File.WriteAllBytes(exe, []);
                host.SaveSettings(settings);
                // Nothing moves, so a picture shows the page at rest.
                new LookStore(host.Paths.Look).Change(look => (look.Animations, look.Music, look.Unlocked) =
                    (false, false, [.. CoreySheet.Shared.Looks.Keys.Where(id => id != Wardrobe.Secret)]));
                new LookStore(host.Paths.Look).Change(look =>
                {
                    look.LastPlayed["Fortnite 14.60"] = DateTimeOffset.Now;
                    look.LastPlayed["Fortnite 12.41"] = DateTimeOffset.Now.AddDays(-1);
                });
                var model = new MainViewModel(host);
                draw(new MainWindow(model), model, Path.GetFullPath(target!));
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        Assert.Null(failure);
    }

    /// <summary>A real dialog window, off the screen: as high as what is in it, its owner dark while it is open, and gone with its close button.</summary>
    private static void CheckDialogWindow()
    {
        var owner = new Window { Content = new System.Windows.Controls.Grid(), Left = -20000, Top = -20000, Width = 300, Height = 200, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        owner.Show();
        var behind = (System.Windows.Controls.Grid)owner.Content;
        var dialog = new MessageDialog("Close the launcher?", "This stops the game, the servers and the backend.", "Close", "Cancel", "Warning", bad: false) { Owner = owner, ShowActivated = false };
        var (height, wanted, shades) = (0d, 0d, 0);
        dialog.ContentRendered += (_, _) =>
        {
            var face = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(dialog, 0);
            (height, wanted, shades) = (face.ActualHeight, face.DesiredSize.Height, behind.Children.Count);
            SystemCommands.CloseWindowCommand.Execute(null, dialog);
        };
        Assert.NotEqual(true, dialog.ShowDialog());
        owner.Close();
        Assert.True(wanted > 100 && Math.Abs(height - wanted) < 2, $"The dialog is {height} high, its content {wanted}");
        Assert.Equal(1, shades);
        Assert.Empty(behind.Children);
    }
}
