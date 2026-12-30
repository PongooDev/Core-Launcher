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
            // The big size as a film, a picture every 150 ms.
            foreach (var ms in suffix.Length == 0 ? [.. Enumerable.Range(1, 62).Select(step => step * 150)] : new[] { 2600, 3600, 4350, 5100, 6600, 8000, 8700, 9000 })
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

    /// <summary>The wardrobe in Settings, every look on him, and the llama following him over Home in order.</summary>
    public static void WriteWardrobe(MainWindow window, MainViewModel model, string folder)
    {
        Directory.CreateDirectory(folder);
        var content = (FrameworkElement)window.Content;
        var (parts, corey) = (window.Parts, (LiveCorey)window.Parts.Corey);
        ((Panel)content).Background = (Brush)Application.Current.Resources["BackgroundBrush"];
        Snapshots.Settle(content, 1180, 820);

        var looks = CoreySheet.Shared.Looks;
        var sheet = new Canvas { Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x0D, 0x45)) };
        foreach (var (look, index) in looks.Values.Select((look, index) => (look, index)))
        {
            var him = new SpriteView();
            him.Wear(look.Pieces, 0);
            him.Play("idle", 0);
            him.MoveTo(new Point(100 + index % 6 * 190, 170 + index / 6 * 200));
            sheet.Children.Add(him);
            var name = new TextBlock { Text = look.Name, Foreground = Brushes.White, FontSize = 13 };
            Canvas.SetLeft(name, 60 + index % 6 * 190);
            Canvas.SetTop(name, 180 + index / 6 * 200);
            sheet.Children.Add(name);
        }

        Snapshots.Settle(sheet, 1160, 1020);
        Snapshots.Save(sheet, Path.Combine(folder, "looks.png"), 1160, 1020);

        model.CurrentPage = LauncherPage.Settings;
        foreach (var (suffix, width, height) in Snapshots.Sizes)
        {
            for (var tab = 0; tab <= 6 && !Snapshots.Descendants<WardrobePanel>(content).Any(); ++tab)
            {
                model.Settings!.SelectedTab = tab;
                Snapshots.Settle(content, width, height);
            }

            var panel = Snapshots.Descendants<WardrobePanel>(content).First();
            foreach (var (picture, change) in new (string, Action)[]
            {
                ("season", () => parts.Look.Change(look => (look.MatchSeason, look.Unlocked) = (true, ["streak3", "winterfest"]))),
                ("picked", () => parts.Look.Change(look => (look.MatchSeason, look.Unlocked, look.Outfit) =
                    (false, [.. looks.Keys.Where(id => looks[id].Group is "streak" or "holiday"), Wardrobe.Llama], ["streak14", "streak30"]))),
            })
            {
                change();
                // It listens only once it is loaded, which needs a window.
                panel.Show();
                Snapshots.Settle(content, width, height);
                panel.BringIntoView(new Rect(0, 0, 100, 900));
                Snapshots.Settle(content, width, height);
                Snapshots.Save(content, Path.Combine(folder, $"wardrobe-{picture}{suffix}.png"), width, height);
            }

            parts.Look.Change(look => (look.MatchSeason, look.Unlocked) = (true, ["streak3", "winterfest"]));
        }

        parts.Look.Change(look => (look.Unlocked, look.Animations, look.MatchSeason) = ([.. looks.Keys, Wardrobe.Llama], true, true));
        model.CurrentPage = LauncherPage.Home;
        Snapshots.Settle(content, 1180, 820);
        corey.StandForPicture();
        for (var moment = 0; moment < 24; ++moment)
        {
            if (moment == 16)
            {
                corey.ClickForPicture();
            }

            corey.Clock.Skip(moment < 8 ? 260 : 900);
            content.UpdateLayout();
            Snapshots.Save(content, Path.Combine(folder, $"pet-{moment:00}.png"), 1180, 820);
        }

        corey.Bubble.Hide();
        corey.SayForPicture("streak7");
        corey.Clock.Skip(2500);
        Snapshots.Settle(content, 1180, 820);
        Snapshots.Save(content, Path.Combine(folder, "gift.png"), 1180, 820);
    }
}
