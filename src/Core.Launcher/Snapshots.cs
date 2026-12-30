using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Core.Launcher.Hosting.Backend;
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

        WriteExtras(model, folder);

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

    /// <summary>Send logs, invite, what's new and stats: what they show, from sample data.</summary>
    private static void WriteExtras(MainViewModel model, string folder)
    {
        void Draw(FrameworkElement view, string name, double width)
        {
            var back = new Border { Background = Application.Current.Resources["BackgroundBrush"] as Brush, Child = view };
            // A window gives its text this colour; these are drawn without one.
            System.Windows.Documents.TextElement.SetForeground(back, Application.Current.Resources["TextBrush"] as Brush);
            back.Measure(new Size(width, double.PositiveInfinity));
            var height = Math.Ceiling(back.DesiredSize.Height);
            Settle(back, width, height);
            Save(back, Path.Combine(folder, name), width, height);
        }

        void Prompt(Invite invite, bool friends, string name)
        {
            var prompt = new InvitePrompt(invite, friends, () => { });
            var view = (FrameworkElement)prompt.Content;
            prompt.Content = null;
            Draw(view, name, 560);
        }

        var state = new RemoteAdminState(false, false, "", [], true, []) { Port = 5595, PublicAddress = "203.0.113.7", Networks = ["192.168.1.20"] };
        Prompt(Invite.Own("Fortnite 14.60", state), false, "invite.png");
        Prompt(Invite.Own("Fortnite 14.60", state with { RemoteAccess = false, PublicAddress = "" }), false, "invite-off.png");
        Prompt(Invite.Friends("Fortnite 14.60", "203.0.113.7"), true, "invite-friends.png");

        var news = new NewsPanel { Margin = new Thickness(16) };
        news.Show(News.Parse(News.Read())[0]);
        Draw(news, "news.png", 420);

        model.Stats.Stats = new PlayerStats(12, 1348, 203);
        Draw(new StatsCard { DataContext = model.Stats, Margin = new Thickness(16) }, "stats.png", 260);
        model.Stats.Stats = null;
        Draw(new StatsCard { DataContext = model.Stats, Margin = new Thickness(16) }, "stats-none.png", 260);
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
