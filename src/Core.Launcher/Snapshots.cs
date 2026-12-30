using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// Draws each page to a PNG without showing a window (<c>CoreLauncher --snapshot &lt;folder&gt;</c>): the layout, colours and
/// text of every page, at the default size and at the smallest one, for review and for the docs.
/// </summary>
public static class Snapshots
{
    private static readonly (LauncherPage Page, string Name)[] Pages =
    [
        (LauncherPage.Home, "home"),
        (LauncherPage.Servers, "servers"),
        (LauncherPage.Islands, "islands"),
        (LauncherPage.Profile, "profile"),
        (LauncherPage.Logs, "logs"),
        (LauncherPage.Corey, "corey"),
        (LauncherPage.Settings, "settings"),
    ];

    private const double PromptWidth = 460;

    private static readonly (string Suffix, double Width, double Height)[] Sizes = [("", 1180, 820), ("-small", 1060, 595)];

    /// <param name="logFilter">What the Logs page's filter box holds while it is drawn, so the filter can be reviewed too.</param>
    /// <param name="hostingPreview">Also draw Servers as it looks hosting, from sample readings (nothing starts).</param>
    public static void Write(MainWindow window, MainViewModel model, string folder, string logFilter = "", bool hostingPreview = false)
    {
        Directory.CreateDirectory(folder);
        var content = (FrameworkElement)window.Content;
        // The window paints this behind its content; a page rendered on its own would be transparent.
        if (content is Panel panel && Application.Current.Resources["BackgroundBrush"] is Brush background)
        {
            panel.Background = background;
        }

        foreach (var (page, name) in Pages)
        {
            model.CurrentPage = page;
            if (page == LauncherPage.Logs)
            {
                model.LogFilter = logFilter;
                // The pane appends buffered lines on its 200 ms timer. Lay the page out and flush them now, so the
                // snapshot shows the lines instead of waiting on a timer the harness never pumps.
                Settle(content, 1180, 820);
                foreach (var view in Descendants<LogView>(content))
                {
                    view.FlushNow();
                }
            }
            foreach (var (suffix, width, height) in Sizes)
            {
                Settle(content, width, height);
                Save(content, Path.Combine(folder, $"{name}{suffix}.png"), width, height);
            }

            if (page == LauncherPage.Logs)
            {
                var (shown, server) = (model.SelectedLog, new LogTabViewModel(new LogChannel("Server 1"), 1));
                server.Channel.Write("Server ready: (a sample line)");
                model.Logs.Add(server);
                model.SelectedLog = server;
                Settle(content, 1180, 820);
                Save(content, Path.Combine(folder, "logs-server.png"), 1180, 820);
                model.SelectedLog = shown;
                model.Logs.Remove(server);
            }

            // Settings is five pages behind one tab strip: draw each one, not just the one it opens on.
            if (page == LauncherPage.Settings && model.Settings is { } settings)
            {
                for (var tab = 1; tab <= 5; ++tab)
                {
                    settings.SelectedTab = tab;
                    Settle(content, 1180, 820);
                    Save(content, Path.Combine(folder, $"settings-tab{tab}.png"), 1180, 820);
                }

                // The remote admin panel sits below the Backend tab's fold: as it is, then with a sample backend's answer.
                settings.SelectedTab = 2;
                foreach (var picture in new[] { "settings-remote-admin-off", "settings-remote-admin" })
                {
                    Settle(content, 1180, 820);
                    Descendants<PasswordBox>(content).FirstOrDefault(box => box.Name == "RemoteAdminPassword")?.BringIntoView(new Rect(0, -120, 100, 330));
                    Settle(content, 1180, 820);
                    Save(content, Path.Combine(folder, $"{picture}.png"), 1180, 820);
                    settings.RemoteAdmin.Show(new(true, true, "helper", [new("viewer", "Viewer"), new("helper", "Helper"), new("manager", "Manager")], true, ["192.168.1.20:5595/admin"]));
                }

                // Your paks sits below the first tab's fold, at both sizes.
                settings.SelectedTab = 0;
                foreach (var (suffix, width, height) in Sizes)
                {
                    Settle(content, width, height);
                    Descendants<UserPaksPanel>(content).FirstOrDefault()?.BringIntoView();
                    Settle(content, width, height);
                    Save(content, Path.Combine(folder, $"settings-paks{suffix}.png"), width, height);
                }
            }
        }

        var prompt = (Panel)new UnsavedChangesPrompt().Content;
        prompt.Background = Application.Current.Resources["BackgroundBrush"] as Brush;
        prompt.Measure(new Size(PromptWidth, double.PositiveInfinity));
        var promptHeight = Math.Ceiling(prompt.DesiredSize.Height);
        Settle(prompt, PromptWidth, promptHeight);
        Save(prompt, Path.Combine(folder, "settings-unsaved.png"), PromptWidth, promptHeight);

        // After the truthful renders, so the normal set never shows sample servers; nothing here starts. 
        if (hostingPreview)
        {
            model.ShowHostingPreview();
            model.CurrentPage = LauncherPage.Servers;
            foreach (var (suffix, width, height) in Sizes)
            {
                Settle(content, width, height);
                Save(content, Path.Combine(folder, $"servers-hosting{suffix}.png"), width, height);
            }

            // Tall enough for every server card, the one with the longest reason last.
            Settle(content, 1180, 1300);
            Save(content, Path.Combine(folder, "servers-hosting-cards.png"), 1180, 1300);

            model.CurrentPage = LauncherPage.Profile;
            // A list filled while it is hidden isn't laid out when it shows without a window: show the page's lists first.
            model.Profile.HasBackups = true;
            Settle(content, 1180, 1120);
            model.Profile.ShowPreview();
            Settle(content, 1180, 1120);
            Save(content, Path.Combine(folder, "profile-moving.png"), 1180, 1120);
        }
    }

    /// <summary>Corey moving, as strips of pictures in order (one per moment), to check how his animations read.</summary>
    public static void WriteCorey(MainWindow window, MainViewModel model, string folder)
    {
        var content = (FrameworkElement)window.Content;
        var corey = (LiveCorey)model.Parts!.Corey;
        model.CurrentPage = LauncherPage.Home;
        Settle(content, 1180, 820);
        model.Parts.Look.Change(look => look.Animations = true);
        Strip("corey-day", 48, 400);
        corey.GoNear(new Point(900, 0));
        Strip("corey-jump", 24, 70);
        corey.Clock.Skip(3000);
        corey.Say("Need help?", null, () => { });
        Strip("corey-bubble", 1, 10);
        Settle(content, 1180, 820);
        Save(content, Path.Combine(folder, "corey-bubble-page.png"), 1180, 820);
        corey.Bubble.Hide();
        corey.Tell(CoreyNews.Failed);
        Settle(content, 1180, 820);
        Save(content, Path.Combine(folder, "corey-failed-page.png"), 1180, 820);
        corey.Bubble.Hide();
        corey.ClickForPicture();
        Strip("corey-party", 48, 120);
        Save(content, Path.Combine(folder, "corey-party-page.png"), 1180, 820);
        corey.Clock.Skip(12000);
        corey.LetGoForPicture(new Point(600, 300));
        Strip("corey-drop", 32, 60);
        foreach (var (page, name) in Pages)
        {
            model.CurrentPage = page;
            foreach (var (suffix, width, height) in Sizes)
            {
                Settle(content, width, height);
                corey.Clock.Skip(1500);
                for (var moment = 0; moment < 40; ++moment)
                {
                    corey.Clock.Skip(1700);
                    if (corey.View.IsHitTestVisible && corey.Covers() is { } covered)
                    {
                        throw new InvalidOperationException($"Corey covers {covered} on {name}{suffix} at {corey.View.Foot}");
                    }
                }

                Settle(content, width, height);
                Save(content, Path.Combine(folder, $"corey-on-{name}{suffix}.png"), width, height);
            }
        }

        void Strip(string name, int count, double step)
        {
            const int Wide = 220, High = 190, Columns = 8;
            var sheet = new DrawingVisual();
            using (var drawing = sheet.RenderOpen())
            {
                for (var index = 0; index < count; ++index)
                {
                    content.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(1180, 820, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(content);
                    var foot = corey.View.Foot;
                    var part = new Int32Rect((int)Math.Clamp(foot.X - Wide / 2, 0, 1180 - Wide), (int)Math.Clamp(foot.Y - High + 40, 0, 820 - High), Wide, High);
                    drawing.DrawImage(new CroppedBitmap(bitmap, part), new Rect(index % Columns * (Wide + 2), index / Columns * (High + 2), Wide, High));
                    corey.Clock.Skip(step);
                }
            }

            var (width, height) = (Math.Min(count, Columns) * (Wide + 2), (count + Columns - 1) / Columns * (High + 2));
            var whole = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            whole.Render(sheet);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(whole));
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            encoder.Save(file);
        }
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

    /// <summary>Lays the page out at one size and lets its bindings and templates run before it is drawn.</summary>
    private static void Settle(FrameworkElement content, double width, double height)
    {
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        content.UpdateLayout();
    }

    private static void Save(FrameworkElement content, string path, double width, double height)
    {
        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
