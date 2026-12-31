using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Servers;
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

    internal static readonly (string Suffix, double Width, double Height)[] Sizes = [("", 1180, 820), ("-small", 1060, 595)];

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

        // He looks for a free place half a second after a page changed.
        var corey = (LiveCorey)model.Parts!.Corey;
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
                corey.Clock.Skip(1100);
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

        WriteSheets(model, content, folder);
        WriteDialogs(model, folder);

        WriteExtras(model, folder);

        // After the truthful renders, so the normal set never shows sample servers; nothing here starts. 
        if (hostingPreview)
        {
            model.ShowHostingPreview();
            // Home after a game that didn't start.
            (model.Message, model.Failure) = ("Fortnite 14.60 closed by itself 9 s after it started (0xC0000005). Logs \u2192 Client may say why.", "sample");
            model.CurrentPage = LauncherPage.Home;
            foreach (var (suffix, width, height) in Sizes)
            {
                Settle(content, width, height);
                Save(content, Path.Combine(folder, $"home-failed{suffix}.png"), width, height);
            }

            (model.Message, model.Failure) = ("", "");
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
            Settle(content, 1060, 595);
            // A list filled while it is hidden isn't laid out when it shows without a window: show the page's lists first.
            model.Profile.HasBackups = true;
            Settle(content, 1180, 1120);
            model.Profile.ShowPreview();
            Settle(content, 1180, 1120);
            Save(content, Path.Combine(folder, "profile-moving.png"), 1180, 1120);
            Settle(content, 1060, 595);
            corey.Clock.Skip(1100);
            Save(content, Path.Combine(folder, "profile-moving-small.png"), 1060, 595);
            WriteHelp(window, model, content, folder);

            // An update waiting and a long name, on the page with the most buttons beside them.
            var name = model.PlayerName;
            model.SetMinimized(true);
            (model.CurrentPage, model.PlayerName) = (LauncherPage.Logs, "A rather long player name");
            Settle(content, 1180, 820);
            // After the refresh that the name asked for, which would take the update away again.
            (model.HasUpdate, model.UpdateText) = (true, "Core 10.10.10 waits: a server has players");
            Settle(content, 1180, 820);
            Settle(content, 1060, 595);
            corey.Clock.Skip(1100);
            Save(content, Path.Combine(folder, "logs-update-small.png"), 1060, 595);
            (model.PlayerName, model.HasUpdate) = (name, false);
            model.SetMinimized(false);
        }
    }

    /// <summary>Servers with all well, one crashed and starting, one that crashed earlier, and Home after the game crashed.</summary>
    internal static void WriteCrashes(MainWindow window, MainViewModel model, string folder)
    {
        Directory.CreateDirectory(folder);
        var content = (FrameworkElement)window.Content;
        if (content is Panel panel && Application.Current.Resources["BackgroundBrush"] is Brush background)
        {
            panel.Background = background;
        }

        var corey = (LiveCorey)model.Parts!.Corey;
        void Draw(string name, Action show)
        {
            foreach (var (suffix, width, height) in Sizes)
            {
                // A refresh that was still queued takes the samples away, so it goes first. Then the switches slide over.
                Settle(content, width, height);
                show();
                Settle(content, width, height);
                Thread.Sleep(400);
                Settle(content, width, height);
                corey.Clock.Skip(1100);
                Save(content, Path.Combine(folder, $"{name}{suffix}.png"), width, height);
            }
        }

        // The first twice: a switch that was never shown doesn't slide over yet.
        model.CurrentPage = LauncherPage.Servers;
        foreach (var (name, crashed, recovering) in new[] { ("servers-normal", false, false), ("servers-normal", false, false), ("servers-crashed-restarting", true, true), ("servers-crashed-earlier", true, false) })
        {
            Draw(name, () => model.ShowServersPreview(crashed, recovering));
        }

        var crash = new Hosting.Processes.GameCrash(DateTimeOffset.Now, Hosting.Processes.GameCrash.FatalError, TimeSpan.FromMinutes(12), false, Hosting.Processes.CrashCause.VideoMemory, []);
        model.CurrentPage = LauncherPage.Home;
        Draw("home-crashed", () => (model.Message, model.Failure, model.HasFailureLogs) = (LauncherHost.CrashMessage(new BuildSettings { Name = "Fortnite 14.60" }, crash), "sample", true));
    }

    /// <summary>A talk with Corey: an answer with steps, small talk, a "which one?" and one he doesn't know.</summary>
    internal static void WriteHelp(MainWindow window, MainViewModel model, FrameworkElement content, string folder)
    {
        model.CurrentPage = LauncherPage.Corey;
        _ = window.AskCorey.AskAsync("what can u help me with");
        Settle(content, 1180, 820);
        Settle(content, 1060, 595);
        Save(content, Path.Combine(folder, "corey-topics-small.png"), 1060, 595);
        foreach (var question in (string[])["hi", "hwo do i turn on bots", "tell me a joke", "how do i start the live event", "whats the capital of france", "how do i spawn henchmen", "quiz me"])
        {
            _ = window.AskCorey.AskAsync(question);
            Settle(content, 1180, 1100);
        }

        Settle(content, 1180, 1100);
        Save(content, Path.Combine(folder, "corey-talk.png"), 1180, 1100);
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
        corey.Clock.Skip(7000);
        model.Parts.Problems.See(Problems.Starts(new ServerSlotView(1, ServerState.Waiting, null, null, 3, [], "", FailedStarts: 3), "Battle Royale server 1", new ProblemAround("14.60", BuildSupport.Full), []));
        corey.Tell(CoreyNews.Problem);
        Settle(content, 1180, 820);
        Save(content, Path.Combine(folder, "corey-problem-page.png"), 1180, 820);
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
                File.AppendAllText(Path.Combine(folder, "corey-places.txt"), $"{name}{suffix}: {corey.PlacesNow()}{Environment.NewLine}");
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

        model.CurrentPage = LauncherPage.Servers;
        Settle(content, 1180, 820);
        corey.Clock.Skip(1500);
        if (corey.SitForPicture())
        {
            Strip("corey-sit", 16, 150);
        }

        // Other screen scales: the same layout, drawn with more pixels.
        model.CurrentPage = LauncherPage.Home;
        foreach (var scale in new[] { 1.25, 1.5 })
        {
            VisualTreeHelper.SetRootDpi(content, new DpiScale(scale, scale));
            Settle(content, 1060, 595);
            corey.Clock.Skip(3000);
            corey.ClickForPicture();
            corey.Clock.Skip(700);
            Settle(content, 1060, 595);
            if (corey.Covers() is { } covered)
            {
                throw new InvalidOperationException($"Corey covers {covered} at {scale}");
            }

            File.AppendAllText(Path.Combine(folder, "corey-places.txt"), $"scale {scale}: unit {corey.View.Unit:0.###}, {corey.PlacesNow()}{Environment.NewLine}");
            var bitmap = new RenderTargetBitmap((int)(1060 * scale), (int)(595 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var body = corey.View.Body;
            var part = new Int32Rect((int)Math.Clamp((body.Left - 60) * scale, 0, (1060 - 220) * scale), (int)((body.Top - 60) * scale), (int)(200 * scale), (int)(140 * scale));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(bitmap, part)));
            using var file = File.Create(Path.Combine(folder, $"corey-scale-{scale * 100:0}.png"));
            encoder.Save(file);
        }

        VisualTreeHelper.SetRootDpi(content, new DpiScale(1, 1));
        Measure();

        // What he costs: the process' own processor time while the real timer runs. No window, so without the drawing on the screen.
        void Measure()
        {
            var process = System.Diagnostics.Process.GetCurrentProcess();
            Settle(content, 1180, 820);
            corey.Clock.Skip(20000);
            Pump(12000); // What the pictures left behind settles first.
            Phase("off", () => model.Parts.Look.Change(look => look.Corey = false));
            Phase("idle", () => model.Parts.Look.Change(look => look.Corey = true));
            Phase("party", corey.ClickForPicture);
            Phase("minimised", () => model.Parts.Activity.SetMinimized(true));
            Phase("still minimised", () => { });
            model.Parts.Activity.SetMinimized(false);

            // All his work is on the window's thread; the rest of the process (compiling, the host) would blur it.
            TimeSpan UiThread()
            {
                process.Refresh();
                var id = GetCurrentThreadId();
                return process.Threads.Cast<System.Diagnostics.ProcessThread>().First(thread => thread.Id == id).TotalProcessorTime;
            }

            void Phase(string name, Action start)
            {
                start();
                process.Refresh();
                var (time, watch, updates) = (UiThread(), System.Diagnostics.Stopwatch.StartNew(), corey.Clock.Updates);
                Pump(15000);
                process.Refresh();
                File.AppendAllText(Path.Combine(folder, "corey-cost.txt"), FormattableString.Invariant(
                    $"{name}: {(UiThread() - time).TotalMilliseconds / watch.Elapsed.TotalMilliseconds * 100:0.00} % of one core on the window's thread, {corey.Clock.Updates - updates} timer updates in 15 s, {process.PrivateMemorySize64 / 1048576} MB private, {GC.GetTotalMemory(true) / 1048576.0:0.0} MB managed, timer {(corey.Clock.Ticking ? "on" : "off")}{Environment.NewLine}"));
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

    /// <summary>Islands with sample islands, a long look at each Settings page, and Settings with a friend's backend.</summary>
    private static void WriteSheets(MainViewModel model, FrameworkElement content, string folder)
    {
        model.CurrentPage = LauncherPage.Islands;
        Settle(content, 1060, 595);
        model.Islands.ShowPreview();
        foreach (var (suffix, width, height) in Sizes)
        {
            Settle(content, width, height);
            Save(content, Path.Combine(folder, $"islands-list{suffix}.png"), width, height);
        }

        // Playing on a friend's backend: Move profile offers the own one.
        model.CurrentPage = LauncherPage.Profile;
        Pump(250);
        (model.UsingRemote, model.Profile.OwnMissing, model.Profile.OwnText) = (true, true, "Your own backend isn't running while you play on a friend's.");
        foreach (var (suffix, width, height) in Sizes)
        {
            Settle(content, width, height);
            Save(content, Path.Combine(folder, $"profile-remote{suffix}.png"), width, height);
        }

        model.UsingRemote = false;
        model.CurrentPage = LauncherPage.Settings;
        if (model.Settings is not { } settings)
        {
            return;
        }

        settings.BackendRemote = true;
        settings.RemoteAddress = "203.0.113.7";
        settings.Message = "Added Fortnite 14.60. Save to keep it.";
        settings.RemoteCheckMessage = "Connected. You can play on it.";
        for (var tab = 0; tab <= 5; ++tab)
        {
            settings.SelectedTab = tab;
            Settle(content, 1060, 595);
            Pump(250);
            Save(content, Path.Combine(folder, $"settings-small-tab{tab}.png"), 1060, 595);
            settings.ShowAdvanced = true;
            Settle(content, 1060, 1500);
            Save(content, Path.Combine(folder, $"settings-long-tab{tab}.png"), 1060, 1500);
            settings.ShowAdvanced = false;
        }

        settings.Message = "";
        settings.BackendOwn = true;
        settings.RemoteAddress = "";
        settings.SelectedTab = 2;
        Settle(content, 1060, 1500);
        Save(content, Path.Combine(folder, "settings-long-own.png"), 1060, 1500);
    }

    /// <summary>Every dialog and the setup window, from their templates: no window is shown.</summary>
    private static void WriteDialogs(MainViewModel model, string folder)
    {
        var firewall = new FirewallPlan(
        [
            new FirewallRule("Core game servers", FirewallProtocol.Udp, [new PortRange(7777, 7800), new PortRange(15000, 15100)], "the game servers"),
            new FirewallRule("Core backend", FirewallProtocol.Tcp, [new PortRange(5595, 5595)], "your backend, so friends can log in"),
        ], FirewallProfiles.Private, "The rules cover Private and Domain networks, the kind this PC is on, and not Public ones.");
        var https = new LocalTrustStatus(LocalTrustState.NotTrusted, "Windows doesn't trust your backend's certificate yet.");
        (string Name, DialogWindow Dialog)[] dialogs =
        [
            ("dialog-firewall", new FirewallPrompt(model.Host, new HostingFirewallStatus(firewall, null, false))),
            ("dialog-https", new LocalHttpsPrompt(model.Host, https)),
            ("dialog-login", new LoginPrompt("Player2", _ => null, "http://127.0.0.1/register")),
            ("dialog-replace", new ReplaceProfilePrompt("Replace this profile?", "Everything Player on your own backend has now (level 12) is replaced by Player's profile from your friend's backend (level 80).\n\nThe old profile is backed up first.")),
            ("dialog-unsaved", new UnsavedChangesPrompt()),
            ("dialog-close", new MessageDialog("Close the launcher?", "This stops the game, the servers and the backend.", "Close", "Cancel", "Warning", bad: false)),
            ("dialog-failed", new MessageDialog("The update failed", "v1.2.3: the download stopped.\n\nThis version goes on working. You can also download CoreLauncher.exe from GitHub yourself.", "OK", null, "Error", bad: true)),
        ];
        ReportViewModel Report(ReportAbout? about, string words) => new(
            new ReportFacts("v2.0.0", "14.60", Core: "build-1234"), new LogRedactor([], []),
            new ReportDoors((_, _) => Task.FromResult<LogBundleResult?>(new(@"C:\Core-logs-2026-01-31-1412.zip", [])), _ => { }, _ => { }, _ => { }), words, about);
        var (sent, posted) = (Report(ReportAbout.Game, "The shotgun doesn't reload"), Report(ReportAbout.Launcher, "The update failed"));
        sent.SendCommand.Execute(null);
        posted.UseDiscordCommand.Execute(null);
        dialogs =
        [
            .. dialogs,
            ("dialog-report", new ReportPrompt(Report(null, ""))),
            ("dialog-report-filled", new ReportPrompt(Report(ReportAbout.Backend, "The Item Shop is empty"))),
            ("dialog-report-sent", new ReportPrompt(sent)),
            ("dialog-report-discord", new ReportPrompt(posted)),
        ];
        foreach (var (name, dialog) in dialogs)
        {
            dialog.ApplyTemplate();
            var face = (FrameworkElement)VisualTreeHelper.GetChild(dialog, 0);
            face.Measure(new Size(dialog.Width, double.PositiveInfinity));
            var height = Math.Ceiling(face.DesiredSize.Height);
            Settle(face, dialog.Width, height);
            Save(face, Path.Combine(folder, $"{name}.png"), dialog.Width, height);
        }

        var setup = new SetupViewModel(model.Host);
        Pump(400);
        var root = (FrameworkElement)new SetupWindow(setup).Content;
        root.DataContext = setup;
        Settle(root, 1060, 595);
        Save(root, Path.Combine(folder, "setup.png"), 1060, 595);
        setup.UseFriendBackend = true;
        setup.FriendAddress = "203.0.113.7";
        Settle(root, 1060, 595);
        Save(root, Path.Combine(folder, "setup-friend.png"), 1060, 595);
        setup.UseFriendBackend = false;
        foreach (var part in new[] { "Node.js", "Core-Backend", "Core DLLs" })
        {
            setup.Steps.Add(new SetupStepViewModel(part));
        }

        setup.Steps[0].Report("Ready", failed: false);
        setup.Steps[0].Finish();
        setup.Steps[1].Report("Downloading", failed: false);
        setup.Installing = true;
        Settle(root, 1060, 595);
        Save(root, Path.Combine(folder, "setup-installing.png"), 1060, 595);
        setup.Steps[1].Report("Core-Backend couldn't be downloaded: no connection. Check this PC's internet, and that no firewall blocks the launcher", failed: true);
        (setup.Installing, setup.Failed, setup.Message) = (false, true, "Core-Backend couldn't be installed: the step above says why. Put that right and try again.");
        Settle(root, 1060, 595);
        Save(root, Path.Combine(folder, "setup-failed.png"), 1060, 595);
    }

    /// <summary>Home's cards with no build, one, and the least room.</summary>
    public static void WriteCards(MainWindow window, MainViewModel model, string folder)
    {
        var content = (FrameworkElement)window.Content;
        model.CurrentPage = LauncherPage.Home;
        Settle(content, 960, 560);
        Save(content, Path.Combine(folder, "home-least.png"), 960, 560);
        var builds = model.Host.Settings.Builds;
        foreach (var count in new[] { 1, 0 })
        {
            var settings = Hosting.Settings.SettingsStore.Clone(model.Host.Settings);
            settings.Builds = [.. builds.Take(count)];
            settings.SelectedBuild = count > 0 ? builds[0].Name : "";
            model.Host.SaveSettings(settings);
            window.Parts.Look.Change(look => look.LastPlayed.Clear());
            Settle(content, 1180, 820);
            Save(content, Path.Combine(folder, $"home-builds{count}.png"), 1180, 820);
        }

        // Without Corey on the cards, and without him anywhere.
        window.Parts.Look.Change(look => look.CoreyOnBuilds = false);
        Settle(content, 1180, 820);
        Save(content, Path.Combine(folder, "home-plain-cards.png"), 1180, 820);
        window.Parts.Look.Change(look => look.Corey = false);
        Settle(content, 1180, 820);
        Save(content, Path.Combine(folder, "home-without-corey.png"), 1180, 820);
        window.Parts.Look.Change(look => (look.Corey, look.CoreyOnBuilds) = (true, true));

        // "Lately" with more than there is room for.
        model.Activity.Clear();
        foreach (var line in new[] { "Settings saved", "Core-Backend is ready on port 5595", "Server 1: ready on UDP 7777", "Server 2: stopped before it was ready, the next start is in 30 s because this PC is busy",
            "The download of the server files was stopped by a lost connection. It goes on by itself.", "Fortnite 14.60 was closed after 32 min" })
        {
            model.Activity.Add(ActivityLine.Of($"[14:32:07.123] {line}"));
        }

        foreach (var (name, width, height) in new[] { ("home-lately", 1180, 820), ("home-lately-small", 1060, 595), ("home-lately-least", 960, 560) })
        {
            Settle(content, width, height);
            Save(content, Path.Combine(folder, $"{name}.png"), width, height);
        }
    }

    /// <summary>A card of every season, for how each outfit fits on it.</summary>
    public static void WriteSeasons(string folder)
    {
        var page = new JumpBackIn();
        var cards = CoreySheet.Shared.Looks.Where(look => look.Value.Season is not null).Select(look => new BuildCard(look.Key, look.Value.Name, look.Key, look.Key) { Played = "Played 13 days ago" }).ToArray();
        var rows = new StackPanel { Background = (Brush)Application.Current.Resources["BackgroundBrush"] };
        foreach (var row in cards.Chunk(5))
        {
            rows.Children.Add(new ItemsControl { ItemsSource = row, ItemTemplate = Descendants<ItemsControl>(Laid(page)).First().ItemTemplate, ItemsPanel = Descendants<ItemsControl>(page).First().ItemsPanel, Margin = new Thickness(12) });
        }

        Settle(rows, 990, 440);
        Save(rows, Path.Combine(folder, "home-seasons.png"), 990, 440);

        static JumpBackIn Laid(JumpBackIn page)
        {
            Settle(page, 990, 440);
            return page;
        }
    }

    /// <summary>Home under each preset without a picture, and Look and sound with the player's own colours.</summary>
    public static void WriteThemes(MainWindow window, MainViewModel model, string folder)
    {
        var content = (FrameworkElement)window.Content;
        var look = window.Parts.Look;
        model.CurrentPage = LauncherPage.Home;
        // Home on every picture, for how the lines and the texts read on each.
        for (var picture = 0; picture < Pictures.Names.Count; ++picture)
        {
            foreach (var (suffix, width, height) in Sizes)
            {
                Settle(content, width, height);
                Save(content, Path.Combine(folder, $"home-picture{picture}{suffix}.png"), width, height);
            }

            window.Parts.Backdrop.Next();
        }

        foreach (var preset in GradientTheme.Presets)
        {
            look.Change(settings => (settings.Pictures, settings.Theme) = (false, preset.Id));
            Settle(content, 1060, 595);
            Save(content, Path.Combine(folder, $"theme-{preset.Id}.png"), 1060, 595);
        }

        model.CurrentPage = LauncherPage.Settings;
        model.Settings!.SelectedTab = 4;
        Settle(content, 1180, 820);
        look.Change(settings => (settings.Pictures, settings.Theme, settings.OwnGradient) = (true, LookSettings.OwnTheme, ["#0A1420", "#10283A", "#1D4A5C", "#6A9FA8", "#A33A5E", "#FFB38A"]));
        // What was hidden is only measured anew when the size changes.
        Settle(content, 1060, 595);
        Settle(content, 1180, 820);
        Save(content, Path.Combine(folder, "settings-look-own.png"), 1180, 820);
        look.Change(settings => settings.Theme = LookSettings.DefaultTheme);
    }

    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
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
    internal static void Settle(FrameworkElement content, double width, double height)
    {
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        content.UpdateLayout();
        if (content.Parent is MainWindow { Parts.Corey: LiveCorey corey })
        {
            corey.LookAgain();
            content.UpdateLayout();
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern int GetCurrentThreadId();

    /// <summary>Gives the switches the time to slide to where they are.</summary>
    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    internal static void Save(FrameworkElement content, string path, double width, double height)
    {
        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
