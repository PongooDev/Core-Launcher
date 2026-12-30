using System.Windows;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Not a check of its own: the update's notice over the window, as PNGs. Runs like <see cref="PagePictures"/>, and alone.</summary>
public sealed class UpdatePictures
{
    [Fact]
    public void DrawTheUpdatesNotice() => PagePictures.Draw((window, model, target) =>
    {
        Directory.CreateDirectory(target);
        var content = (FrameworkElement)window.Content;
        window.Background ??= (System.Windows.Media.Brush)Application.Current.Resources["BackgroundBrush"];
        foreach (var (theme, look) in new (string, Action<LookSettings>)[]
        {
            ("dark", _ => { }),
            ("light", settings => (settings.Theme, settings.OwnGradient) = (LookSettings.OwnTheme, ["#8FA6B8", "#A9BCCB", "#C3D2DD", "#E4EDF3", "#2F6FC4", "#BFE8FF"])),
        })
        {
            window.Parts.Look.Change(look);
            foreach (var (page, suffix, width, height, percent) in new (LauncherPage, string, double, double, int?)[] { (LauncherPage.Home, "", 1180, 820, 45), (LauncherPage.Servers, "-small", 960, 560, null), (LauncherPage.Home, "-large", 1920, 1040, 80) })
            {
                model.CurrentPage = page;
                Snapshots.Settle(content, width, height);
                Snapshots.Save(content, Path.Combine(target, $"before-{theme}{suffix}.png"), width, height);
                window.Cover.Show(OwnUpdateStage.Updating, "2.0.10", percent, false);
                Snapshots.Settle(content, width, height);
                Assert.True(window.Cover.IsVisible || window.Cover.Visibility == Visibility.Visible);
                Assert.Equal(Visibility.Hidden, window.Root.Visibility);
                Assert.False(window.Parts.Activity.Animate);
                Assert.True(window.Cover.Keeps(System.Windows.Input.Key.Enter));
                Snapshots.Save(content, Path.Combine(target, $"updating-{theme}{suffix}.png"), width, height);
                window.Cover.Later.Visibility = Visibility.Visible;
                Snapshots.Settle(content, width, height);
                Snapshots.Save(content, Path.Combine(target, $"notnow-{theme}{suffix}.png"), width, height);
                window.Cover.Show(OwnUpdateStage.Failed, "2.0.10", null, false);
                Snapshots.Settle(content, width, height);
                Assert.Equal((Visibility.Collapsed, Visibility.Visible, false), (window.Cover.Visibility, window.Root.Visibility, window.Parts.Activity.Covered));
                Assert.False(window.Cover.Keeps(System.Windows.Input.Key.Enter));
            }
        }
    });
}
