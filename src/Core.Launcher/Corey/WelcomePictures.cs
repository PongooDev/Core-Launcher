using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>Pictures of what the first start and the wardrobe look like, for review (as <see cref="Snapshots"/>).</summary>
public static class WelcomePictures
{
    /// <summary>The first start in order: moments of the intro, his question, every stop of the tour and one way between two.</summary>
    public static void Write(MainWindow window, MainViewModel model, string folder)
    {
        Directory.CreateDirectory(folder);
        var content = (FrameworkElement)window.Content;
        ((Panel)content).Background = (Brush)Application.Current.Resources["BackgroundBrush"];
        var (welcome, look) = (window.Parts.Welcome, window.Parts.Look);
        model.CurrentPage = LauncherPage.Home;
        foreach (var (suffix, width, height) in Snapshots.Sizes)
        {
            look.Change(settings => (settings.Animations, settings.IntroSeen, settings.TourSeen) = (true, false, false));
            Snapshots.Settle(content, width, height);
            welcome.Flow.Open();
            // Its clock stands still, so each picture shows its own moment.
            window.Parts.Activity.SetMinimized(true);
            foreach (var ms in new[] { 300, 880, 1500, 1720, 1850, 2400, 3000, 3300, 3700, 4600, 5400, 6500, 7850 })
            {
                welcome.Intro!.Show(ms);
                Snapshots.Settle(content, width, height);
                Snapshots.Save(content, Path.Combine(folder, $"intro-{ms:0000}{suffix}.png"), width, height);
            }

            welcome.Flow.IntroOver();
            window.Parts.Activity.SetMinimized(false);
            look.Change(settings => settings.Animations = false);
            // Its own look for a quiet moment comes first: nothing runs here, so that finds none.
            Snapshots.Settle(content, width, height);
            welcome.Flow.Quiet();
            Snapshots.Settle(content, width, height);
            Snapshots.Save(content, Path.Combine(folder, $"tour-0{suffix}.png"), width, height);
            welcome.Flow.Answer(true);
            for (var stop = 1; stop <= TourPlan.Stops.Count; ++stop)
            {
                Snapshots.Settle(content, width, height);
                Snapshots.Save(content, Path.Combine(folder, $"tour-{stop}{suffix}.png"), width, height);
                if (stop == 2)
                {
                    look.Change(settings => settings.Animations = true);
                    welcome.Flow.Next();
                    for (var part = 1; part <= 5; ++part)
                    {
                        for (var tick = 0; tick < 9; ++tick)
                        {
                            welcome.Tour!.Tick(33);
                        }

                        content.UpdateLayout();
                        Snapshots.Save(content, Path.Combine(folder, $"way-{part}{suffix}.png"), width, height);
                    }

                    look.Change(settings => settings.Animations = false);
                    continue;
                }

                welcome.Flow.Next();
            }

            welcome.PlayIntro();
            Snapshots.Settle(content, width, height);
            Snapshots.Save(content, Path.Combine(folder, $"intro-still-1{suffix}.png"), width, height);
            welcome.Intro!.Show(1300);
            Snapshots.Settle(content, width, height);
            Snapshots.Save(content, Path.Combine(folder, $"intro-still-2{suffix}.png"), width, height);
            welcome.Flow.IntroOver();
            Snapshots.Settle(content, width, height);
            Snapshots.Save(content, Path.Combine(folder, $"after{suffix}.png"), width, height);
        }
    }
}
