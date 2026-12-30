using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>For looking at, not part of what runs: what Corey does by himself and with the mouse, moment after moment. Fails when he isn't where he should be.</summary>
public static class TrickPictures
{
    public static void Write(MainWindow window, MainViewModel model, string folder)
    {
        Directory.CreateDirectory(folder);
        var content = (FrameworkElement)window.Content;
        var (parts, corey) = (window.Parts, (LiveCorey)window.Parts.Corey);
        ((System.Windows.Controls.Panel)content).Background = (Brush)Application.Current.Resources["BackgroundBrush"];
        parts.Look.Change(look => (look.Animations, look.MatchSeason) = (true, true));
        parts.Activity.SetFocused(true);
        model.CurrentPage = LauncherPage.Home;
        foreach (var (suffix, width, height) in Snapshots.Sizes)
        {
            Snapshots.Settle(content, width, height);
            corey.StandForPicture();
            corey.Clock.Skip(300);
            // The llama comes along.
            parts.Look.Change(look => look.Unlocked.Add(Wardrobe.Llama));
            corey.Clock.Skip(300);
            parts.Activity.SetGameRunning(true);
            corey.Tell(CoreyNews.StreakGrew, "4");
            Strip($"trick-bus{suffix}", 24, 330);
            Check(corey.IsAway && corey.View.Opacity == 0 && !corey.Clock.Ticking, "away, and nothing runs");
            parts.Activity.SetFocused(false);
            Check(!corey.Clock.Ticking, "nothing runs during the game");
            parts.Activity.SetFocused(true);
            parts.Activity.SetGameRunning(false);
            Strip($"trick-glide{suffix}", 24, 180);
            corey.Clock.Skip(3000);
            Check(!corey.IsAway && corey.Covers() is null, "back on his place");
            parts.Look.Change(look => look.Unlocked.Remove(Wardrobe.Llama));

            corey.ThrowForPicture(new Point(width * 0.6, height * 0.6), new Vector(1500, -900));
            Strip($"trick-throw{suffix}", 32, 90);
            corey.Clock.Skip(3000);
            Check(corey.Covers() is null, "thrown, he covers something");

            void Strip(string name, int count, double step)
            {
                const int Columns = 4;
                const double Scale = 0.36;
                var (wide, high) = (width * Scale, height * Scale);
                Draw(name, count, step, Columns, wide, high, (_, drawing, place) =>
                {
                    var bitmap = new RenderTargetBitmap((int)(width * Scale * 2), (int)(height * Scale * 2), 96 * Scale * 2, 96 * Scale * 2, PixelFormats.Pbgra32);
                    bitmap.Render(content);
                    drawing.DrawImage(bitmap, place);
                });
            }
        }

        corey.StandForPicture();
        corey.PetForPicture();
        Check(corey.View.Animation == "petted", "petted");
        Close("trick-petted", 8, 180, _ => { });
        corey.Clock.Skip(2000);
        corey.StandForPicture();
        Close("trick-gaze", 8, 10, index =>
        {
            var angle = index * Math.PI / 4;
            corey.MouseForPicture(new Point(corey.View.Foot.X + Math.Cos(angle) * 120, corey.View.Foot.Y - 54 - Math.Sin(angle) * 120));
        });
        corey.MouseForPicture(null);
        corey.HearMusic(true);
        corey.Do("headphones", 6000);
        Close("trick-headphones", 8, 240, _ => { });
        corey.HearMusic(false);
        Check(corey.View.Animation == "idle", "headphones off with the music");

        static void Check(bool right, string what)
        {
            if (!right)
            {
                throw new InvalidOperationException($"Corey's tricks: {what}");
            }
        }

        void Close(string name, int count, double step, Action<int> before) => Draw(name, count, step, 8, 240, 210, (index, drawing, place) =>
        {
            before(index);
            content.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var foot = corey.View.Foot;
            var part = new Int32Rect((int)Math.Clamp(foot.X - 120, 0, content.ActualWidth - 240), (int)Math.Clamp(foot.Y - 175, 0, content.ActualHeight - 210), 240, 210);
            drawing.DrawImage(new CroppedBitmap(bitmap, part), place);
        });

        void Draw(string name, int count, double step, int columns, double wide, double high, Action<int, DrawingContext, Rect> one)
        {
            var sheet = new DrawingVisual();
            using (var drawing = sheet.RenderOpen())
            {
                for (var index = 0; index < count; ++index)
                {
                    content.UpdateLayout();
                    one(index, drawing, new Rect(index % columns * (wide + 2), index / columns * (high + 2), wide, high));
                    corey.Clock.Skip(step);
                }
            }

            var whole = new RenderTargetBitmap((int)(columns * (wide + 2)), (int)((count + columns - 1) / columns * (high + 2)), 96, 96, PixelFormats.Pbgra32);
            whole.Render(sheet);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(whole));
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            encoder.Save(file);
        }
    }
}
