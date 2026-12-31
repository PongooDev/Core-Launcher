using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>For looking at, not part of what runs: what Corey does by himself and with the mouse, moment after moment. Fails when he isn't where he should be.</summary>
public static class TrickPictures
{
    /// <summary>The start of a game picture by picture, 20 a second, for a film: one that takes a while, one that is quick, one that fails.</summary>
    public static void WriteBus(MainWindow window, MainViewModel model, string folder)
    {
        var content = (FrameworkElement)window.Content;
        var (parts, corey) = (window.Parts, (LiveCorey)window.Parts.Corey);
        ((System.Windows.Controls.Panel)content).Background = (Brush)Application.Current.Resources["BackgroundBrush"];
        parts.Look.Change(look => (look.Animations, look.MatchSeason) = (true, true));
        parts.Activity.SetFocused(true);
        model.SetMinimized(true);
        model.CurrentPage = LauncherPage.Home;
        corey.Clock.ByHand = true;
        foreach (var (suffix, width, height) in Snapshots.Sizes)
        {
            Snapshots.Settle(content, width, height);
            Cost();
            if (Environment.GetEnvironmentVariable("CORE_PICTURES_COST") is not null)
            {
                continue;
            }

            Film("slow", 12_000, plays: true);
            Film("quick", 1500, plays: true);
            Film("fails", 7000, plays: false);

            // What it takes: how often it wakes, the work each time, and the stage drawn without a graphics card.
            void Cost()
            {
                corey.StandForPicture(suffix.Length > 0 ? 690 : 760);
                corey.Clock.Skip(300);
                Set(true, false);
                Measure("comes, on board and up", 5000);
                corey.Clock.Skip(10_000);
                for (var again = 0; again < 3; ++again)
                {
                    Measure("waits", 60_000);
                }

                var stage = (FrameworkElement)VisualTreeHelper.GetParent(corey.View);
                var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (var draw = 0; draw < 200; ++draw)
                {
                    corey.Clock.Skip(250);
                    bitmap.Clear();
                    bitmap.Render(stage);
                }

                File.AppendAllText(Path.Combine(folder, "bus-cost.txt"), FormattableString.Invariant($"{suffix} the stage drawn: {watch.Elapsed.TotalMilliseconds / 200:0.00} ms{Environment.NewLine}"));
                Set(false, true);
                Measure("leaves", 4000);
                parts.Activity.SetFocused(false);
                parts.Activity.SetFocused(true);
                Set(false, false);
                corey.Clock.Skip(6000);
            }

            void Measure(string what, double ms)
            {
                var (updates, watch) = (corey.Clock.Updates, System.Diagnostics.Stopwatch.StartNew());
                corey.Clock.Skip(ms);
                updates = corey.Clock.Updates - updates;
                File.AppendAllText(Path.Combine(folder, "bus-cost.txt"), FormattableString.Invariant($"{suffix} {what}: {updates / ms * 1000:0.0} updates a second, {watch.Elapsed.TotalMilliseconds * 1000 / updates:0} us each, {watch.Elapsed.TotalMilliseconds / ms * 1000:0.00} ms of work a second{Environment.NewLine}"));
            }

            void Film(string name, double loads, bool plays)
            {
                var into = Directory.CreateDirectory(Path.Combine(folder, name + suffix)).FullName;
                corey.StandForPicture(suffix.Length > 0 ? 690 : 760);
                corey.Bubble.Hide();
                corey.Clock.Skip(300);
                Shoot(into, 500);
                Set(true, false);
                Shoot(into, loads);
                Set(false, plays);
                Shoot(into, 5500);
                parts.Activity.SetFocused(false);
                parts.Activity.SetFocused(true);
                Set(false, false);
                corey.Clock.Skip(6000);
            }

            void Set(bool loading, bool playing)
            {
                model.Windows.Pretend(loading, playing);
                parts.Activity.SetGame(loading, playing);
                model.GameLoading = model.Busy = loading;
                model.PlayStep = loading ? "Starting the game" : "";
                model.Status = loading ? GameWindows.LoadingText : playing ? "Playing as Player" : "Ready to play";
            }

            void Shoot(string into, double ms)
            {
                for (var at = 0d; at < ms; at += 50)
                {
                    content.UpdateLayout();
                    var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(content);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var file = File.Create(Path.Combine(into, $"{Directory.GetFiles(into).Length:0000}.png")))
                    {
                        encoder.Save(file);
                    }

                    corey.Clock.Skip(50);
                }
            }
        }
    }

    public static void Write(MainWindow window, MainViewModel model, string folder)
    {
        Directory.CreateDirectory(folder);
        var content = (FrameworkElement)window.Content;
        var (parts, corey) = (window.Parts, (LiveCorey)window.Parts.Corey);
        ((System.Windows.Controls.Panel)content).Background = (Brush)Application.Current.Resources["BackgroundBrush"];
        parts.Look.Change(look => (look.Animations, look.MatchSeason) = (true, true));
        parts.Activity.SetFocused(true);
        // Its once-a-second look at the real games would end the starts made up here.
        model.SetMinimized(true);
        corey.Clock.ByHand = true;
        model.CurrentPage = LauncherPage.Home;
        foreach (var (suffix, width, height) in Snapshots.Sizes)
        {
            Snapshots.Settle(content, width, height);
            corey.StandForPicture();
            corey.Clock.Skip(300);
            // The llama comes along.
            parts.Look.Change(look => look.Unlocked.Add(Wardrobe.Llama));
            corey.Clock.Skip(300);
            // A start whose window is there after 3 seconds, one that takes 60, and one that fails after 10.
            Load(true);
            corey.Clock.Skip(3000);
            Check(corey.Bubble.Showing || suffix.Length > 0, "in the bus, and it says so");
            Load(false, playing: true);
            corey.Clock.Skip(7000);
            Check(corey.IsAway && !corey.Clock.Ticking, $"3 s: off with the window{suffix}: {corey.View.Animation} at {corey.View.Foot}, bus {corey.BusIsHere}");
            corey.Clock.Skip(5000);
            Check(corey.IsAway, "he stays away during the game");
            Back();

            // The whole flight, look by look: over no text, no button, no card and not over the box of states.
            Load(true);
            Fly("comes", 90);
            Check(corey.IsWaiting, $"the bus came{suffix}");
            Load(false, playing: true);
            Fly("goes", 60);
            Check(corey.IsAway, "and went");
            Back();

            Load(true);
            Strip($"trick-load{suffix}", 12, 330);
            var updates = corey.Clock.Updates;
            corey.Clock.Skip(30_000);
            Check(corey.IsWaiting && corey.View.Opacity == 1, $"30 s: he waits{suffix}: {corey.View.Animation} at {corey.View.Foot}");
            File.AppendAllText(Path.Combine(folder, "trick-load.txt"), $"waiting{suffix}: {(corey.Clock.Updates - updates) / 30.0:0.0} timer updates a second{Environment.NewLine}");
            corey.Clock.Skip(14_000);
            Check(corey.Bubble.Showing, "the second line after 45 s");
            Strip($"trick-still{suffix}", 4, 500);

            // Minimised, nothing runs; back again he still waits. The same with the window up meanwhile.
            parts.Activity.SetMinimized(true);
            Check(!corey.Clock.Ticking, "minimised, nothing runs");
            parts.Activity.SetMinimized(false);
            Check(corey.IsWaiting && corey.Clock.Ticking, "back, he still waits");
            foreach (var page in new[] { LauncherPage.Settings, LauncherPage.Servers, LauncherPage.Home })
            {
                model.CurrentPage = page;
                Snapshots.Settle(content, width, height);
                corey.Clock.Skip(7000);
                Check(corey.Covers() is null && !(corey.IsWaiting && corey.CoversWithBus()), $"loading, he covers something on {page}{suffix}");
                Check(corey.IsWaiting == corey.BusIsHere && corey.View.Opacity == 1, $"loading, on {page}{suffix}: {corey.View.Animation}");
            }

            corey.Clock.Skip(6000);
            Check(corey.IsWaiting, $"back on Home he is in the bus again{suffix}: loading {parts.Activity.GameLoading}, {corey.View.Animation} at {corey.View.Foot}");
            Load(false, playing: true);
            corey.Tell(CoreyNews.StreakGrew, "4");
            Strip($"trick-bus{suffix}", 12, 250);
            Check(corey.IsAway && corey.View.Opacity == 0 && !corey.Clock.Ticking, "away, and nothing runs");
            corey.Clock.Skip(1000);
            parts.Activity.SetFocused(false);
            Check(!corey.Clock.Ticking, "nothing runs during the game");
            parts.Activity.SetFocused(true);
            Load(false);
            Strip($"trick-glide{suffix}", 24, 180);
            corey.Clock.Skip(3000);
            Check(!corey.IsAway && corey.Covers() is null, "back on his place");
            parts.Look.Change(look => look.Unlocked.Remove(Wardrobe.Llama));

            corey.ThrowForPicture(new Point(width * 0.6, height * 0.6), new Vector(1500, -900));
            Strip($"trick-throw{suffix}", 32, 90);
            corey.Clock.Skip(3000);
            Check(corey.Covers() is null, "thrown, he covers something");

            // A start that fails: he gets out, no flight.
            corey.StandForPicture();
            corey.Bubble.Hide();
            Load(true);
            corey.Clock.Skip(10_000);
            Load(false);
            corey.Tell(CoreyNews.Failed);
            Strip($"trick-failed{suffix}", 12, 330);
            corey.Clock.Skip(1500);
            Check(!corey.BusIsHere && !corey.IsAway && corey.View.Opacity == 1 && corey.Covers() is null && corey.Bubble.Showing, "failed: he is out again and asks");

            // Failed while minimised, and before the bus was there.
            Load(true);
            corey.Clock.Skip(4000);
            parts.Activity.SetMinimized(true);
            Load(false);
            parts.Activity.SetMinimized(false);
            corey.Clock.Skip(1500);
            Check(!corey.BusIsHere && !corey.IsAway && corey.View.Opacity == 1, "failed while minimised");
            corey.StandForPicture();
            Load(true);
            corey.Clock.Skip(500);
            Load(false);
            corey.Clock.Skip(4000);
            Check(!corey.BusIsHere && !corey.IsAway && corey.View.Opacity == 1, "failed at once");

            // Animations off: no bus, the same words.
            parts.Look.Change(look => look.Animations = false);
            corey.StandForPicture();
            Load(true);
            Check(!corey.BusIsHere && corey.Bubble.Showing, "still, he says it loads");
            Strip($"trick-loadstill{suffix}", 1, 10);
            corey.Clock.Skip(46_000);
            Check(corey.Bubble.Showing, "still, the second line");
            Load(false);
            Check(!corey.Bubble.Showing, "still, the words go with the loading");
            parts.Look.Change(look => look.Animations = true);
            corey.Clock.Skip(2000);

            void Load(bool on, bool playing = false)
            {
                model.Windows.Pretend(on, playing);
                parts.Activity.SetGame(on, playing);
                model.GameLoading = model.Busy = on;
                model.PlayStep = on ? "Starting the game" : "";
                model.Status = on ? GameWindows.LoadingText : playing ? "Playing as Player" : "Ready to play";
            }

            void Fly(string what, int looks)
            {
                for (var look = 0; look < looks; ++look)
                {
                    corey.Clock.Skip(50);
                    Check(!corey.BusIsHere || !corey.CoversWithBus(), $"the bus {what} over something{suffix}: {corey.BusBox}");
                }
            }

            void Back()
            {
                parts.Activity.SetFocused(false);
                parts.Activity.SetFocused(true);
                Load(false);
                corey.Clock.Skip(5000);
                Check(!corey.IsAway, "he comes back");
                corey.StandForPicture();
                corey.Bubble.Hide();
            }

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

        // Held, shaken, and let go from three heights.
        corey.StandForPicture();
        var bar = corey.View.Foot;
        corey.PickUpForPicture(bar with { Y = bar.Y - 60 });
        Close("trick-held", 8, 130, index =>
        {
            if (index == 4)
            {
                corey.ShakeForPicture();
                Check(corey.View.Animation == "carried_tight", "shaken, he holds on");
            }
        });
        foreach (var (height, reaction) in new[] { (40, "drop_small"), (180, "drop_middle"), (400, "drop_high") })
        {
            corey.LetGoForPicture(bar with { Y = bar.Y - height });
            corey.Clock.Skip(Math.Sqrt(height / 1300d) * 1000 + 40);
            Check(corey.View.Animation == reaction, $"{height} high: {corey.View.Animation} instead of {reaction}");
            Check(corey.View.IsHitTestVisible, "he can be picked up again");
            Close($"trick-{reaction}", 24, 200, _ => { });
            corey.Clock.Skip(5000);
        }

        foreach (var rest in new[] { "ground_down", "ground_lean", "ground_yawn", "ground_doze" })
        {
            corey.StandForPicture();
            parts.Look.Change(look => look.Unlocked.Add(Wardrobe.Llama));
            corey.Clock.Skip(200);
            corey.SitDownForPicture(rest);
            Close($"trick-{rest}", 8, Math.Max(200, CoreySheet.Shared.Anims[rest].Length / 8), _ => { });
            corey.Say("Hello");
            Check(!Sitting.IsSitting(corey.View.Animation), "a bubble gets him up");
            corey.Bubble.Hide();
            parts.Look.Change(look => look.Unlocked.Remove(Wardrobe.Llama));
        }

        foreach (var idle in new[] { "stretch", "scratch", "one_leg", "knock" })
        {
            corey.StandForPicture();
            corey.Do(idle);
            Close($"trick-{idle}", 8, CoreySheet.Shared.Anims[idle].Length / 8, _ => { });
        }

        // Left alone, on every page: does he sit, and does he keep off everything?
        if (!CoreyMind.IsNight(DateTime.Now))
        {
            foreach (var page in Enum.GetValues<LauncherPage>())
            {
                model.CurrentPage = page;
                foreach (var (suffix, width, height) in Snapshots.Sizes)
                {
                    Snapshots.Settle(content, width, height);
                    corey.Clock.Skip(3000);
                    var (sits, first) = (0, -1);
                    var did = new SortedSet<string>();
                    for (var second = 0; second < 240; ++second)
                    {
                        corey.Clock.Skip(1000);
                        did.Add(corey.View.Animation);
                        if (Sitting.IsSitting(corey.View.Animation))
                        {
                            (sits, first) = (sits + 1, first < 0 ? second : first);
                        }

                        Check(!corey.View.IsHitTestVisible || corey.Covers() is null, $"covers something on {page}{suffix} during {corey.View.Animation}");
                    }

                    File.AppendAllText(Path.Combine(folder, "trick-sits.txt"), $"{page}{suffix}: sat {sits} of 240 s, first after {first} s; {string.Join(" ", did)}{Environment.NewLine}");
                    Check(sits >= 15 || corey.View.Opacity == 0, $"never sat on {page}{suffix}");
                }
            }
        }

        model.CurrentPage = LauncherPage.Home;
        Snapshots.Settle(content, 1060, 595);
        corey.StandForPicture();
        corey.HearMusic(true);
        corey.Do("headphones", 6000);
        Close("trick-headphones", 8, 240, _ => { });
        corey.HearMusic(false);
        Check(corey.View.Animation == "idle", "headphones off with the music");

        foreach (var (name, pastime, animation) in new (string, Pastime, string?)[]
        {
            ("pond", Pastimes.Pond, null), ("boot", Pastimes.Pond, "pond_boot"), ("llama", Pastimes.Pond, "pond_llama"), ("ramp", Pastimes.Ramp, null), ("chest", Pastimes.Chest, null),
            ("bush", Pastimes.Bush, null), ("peek", Pastimes.Peek, null), ("campfire", Pastimes.Campfire, null),
        })
        {
            // At the smallest size there is no free way to the window's sides from most places.
            Snapshots.Settle(content, 1180, 820);
            corey.Bubble.Hide();
            Check(StandWithRoom(), $"room for {name} on Home");
            var length = animation is null && name is "bush" or "peek" ? 5200 : CoreySheet.Shared.Anims[animation ?? pastime.Name].Length;
            Close($"trick-{name}", 24, length / 24, index =>
            {
                if (name == "bush" && index == 14)
                {
                    corey.MouseForPicture(corey.View.Foot);
                    Check(corey.View.Animation == "bush_out", "out of the bush when the mouse comes");
                }
            });
            corey.MouseForPicture(null);
            corey.Clock.Skip(1200);
            Check(corey.Covers() is null, $"after {name} he covers something");

            // A bubble, and news, end it at once.
            foreach (var interrupt in new Action[] { () => corey.Say("Hello"), () => corey.Tell(CoreyNews.ServerReady), () => corey.Hold().Dispose() })
            {
                corey.Bubble.Hide();
                Check(StandWithRoom(), $"room for {name} again");
                corey.Clock.Skip(name == "peek" ? 2500 : 700);
                interrupt();
                Check(corey.View.Animation is "idle" or "cheer" or "jump" or "fall" or "land", $"{name} goes on after an interruption: {corey.View.Animation}");
                corey.Clock.Skip(2500);
                Check(corey.View.Opacity > 0 && corey.Covers() is null, $"after {name} was interrupted");
            }

            bool StandWithRoom() => new[] { 800, 100, 300, 500, 1000, 1100 }.Any(x =>
            {
                corey.StandForPicture(x);
                return corey.PassTimeForPicture(pastime, animation);
            });
        }

        // Which pages and sizes have room for what.
        foreach (var page in Enum.GetValues<LauncherPage>())
        {
            model.CurrentPage = page;
            foreach (var (suffix, width, height) in Snapshots.Sizes)
            {
                Snapshots.Settle(content, width, height);
                corey.Clock.Skip(3000);
                var room = Pastimes.All.Append(Pastimes.Campfire).Append(Pastimes.Pond).Where(pastime => corey.PassTimeForPicture(pastime)).Select(pastime => pastime.Name).ToArray();
                corey.Hold().Dispose();
                corey.Clock.Skip(2000);
                File.AppendAllText(Path.Combine(folder, "trick-room.txt"), $"{page}{suffix}: {string.Join(", ", room)}{Environment.NewLine}");
            }
        }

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
