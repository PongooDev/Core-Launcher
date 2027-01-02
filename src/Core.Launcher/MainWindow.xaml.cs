using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;

    /// <summary>The last state that wasn't minimized, so closing a minimized window keeps it maximized next time.</summary>
    private bool _maximized;
    private bool _closing;
    private bool _stopping;
    private bool _asked;

    public MainWindow(MainViewModel model)
    {
        InitializeComponent();
        _model = model;
        Parts = new LauncherParts(model);
        model.Parts = Parts;
        DataContext = model;
        BackdropPlace.Content = Parts.Backdrop.View;
        Appear.Allowed = () => Parts.Activity.Animate;
        Music.Attach(Parts.Music);
        AskCorey.Attach(Parts);
        Parts.Corey.Attach(CoreyStage, Parts, model);
        Parts.Welcome.Attach(this, Root, CoreyStage);
        Cover.Attach(model.Host.Update, Parts, Root);
        Parts.Look.Changed += NameHelp;
        NameHelp();
        Activated += (_, _) => Parts.Activity.SetFocused(true);
        Deactivated += (_, _) => Parts.Activity.SetFocused(false);
        ApplyWindowSize(model.Host.Settings);
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized)
            {
                _maximized = WindowState == WindowState.Maximized;
            }

            _model.SetMinimized(WindowState == WindowState.Minimized);
            Parts.Activity.SetMinimized(WindowState == WindowState.Minimized);
            FitMaximized();
        };
        FitMaximized();
        model.ShowAccount = Account.Show;
        model.PickFolder = PickFolder;
        model.PromptLogin = (suggestion, validate) => LoginPrompt.Ask(this, suggestion, validate, _model.RegisterUrl);
        model.Islands.PickSaveFile = PickIslandSaveFile;
        model.Islands.PickOpenFile = PickIslandOpenFile;
        model.Profile.ConfirmReplace = (question, message) => ReplaceProfilePrompt.Ask(this, question, message);
        model.AskReport = report => new ReportPrompt(report) { Owner = this }.ShowDialog();
        model.AskUnreleasedIslands = () => MessageDialog.Ask(this, "Give players the island too?",
            "Players only have the Battle Royale island while Unreleased Creative Islands is on in the admin panel, and it is off now. It also gives them the build's other unreleased islands.\n\nYou can turn it off again in the panel: Settings, Gameplay, STW & Cosmetics.", "Turn it on", "Not now");
        model.AskUnsaved = () => UnsavedChangesPrompt.Ask(this);
        TaskbarItemInfo = new TaskbarItemInfo();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.HostingLine) or nameof(MainViewModel.Hosting) or nameof(MainViewModel.AssetsVisible) or nameof(MainViewModel.AssetsPercent)
                or nameof(MainViewModel.AssetsFailed) or nameof(MainViewModel.AssetsIndeterminate))
            {
                TellTaskbar();
            }
        };
        TellTaskbar();
        Loaded += OnLoaded;
        Loaded += (_, _) => News.ShowUnseen(Parts.Look, model.Host.Updater.Current);
        ContentRendered += (_, _) => Parts.Welcome.AfterIntro(MakePages);
        Parts.Activity.GameEnded += () => _ = model.Stats.RefreshAsync(again: true);
    }

    /// <summary>Background, music, Corey and the rest around the pages.</summary>
    public LauncherParts Parts { get; }

    /// <summary>Makes the pages that weren't shown yet, one each time nothing else is to do, so the first click on one opens it at once.</summary>
    private void MakePages()
    {
        if (Pages.Children.OfType<LazyPage>().FirstOrDefault(page => page.Child is null) is { } next)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                next.Make();
                MakePages();
            });
        }
    }

    /// <summary>For a host whose launcher is minimized: how many servers are ready in its name, and the download of server files as a bar.</summary>
    private void TellTaskbar()
    {
        if (_stopping)
        {
            return;
        }

        Title = _model.Hosting ? $"Core Launcher · {_model.HostingLine}" : "Core Launcher";
        TaskbarItemInfo.ProgressValue = _model.AssetsFailed ? 1 : _model.AssetsPercent / 100;
        TaskbarItemInfo.ProgressState = !_model.AssetsVisible ? TaskbarItemProgressState.None
            : _model.AssetsFailed ? TaskbarItemProgressState.Error
            : _model.AssetsIndeterminate ? TaskbarItemProgressState.Indeterminate
            : TaskbarItemProgressState.Normal;
    }

    /// <summary>With Corey switched off, his page is plain Help.</summary>
    private void NameHelp()
    {
        var his = Parts.Look.Current.Corey;
        (CoreyItem.Tag, CoreyItem.Content) = his ? ("Corey", "Ask Corey") : ("Ask", "Help");
        AskCorey.Heading.Text = his ? "Ask Corey" : "Help";
        Home.Ask.NameIt(his);
    }

    /// <summary>A maximized window with its own title bar reaches over the screen's edges by the resize frame, so the content moves in.</summary>
    private void FitMaximized()
    {
        var maximized = WindowState == WindowState.Maximized;
        Root.Margin = maximized ? new Thickness(7) : default;
        MaximizeIcon.Kind = maximized ? "RestoreDown" : "Maximize";
    }

    /// <summary>Before anything else gets the key: the tour and the intro listen on the window.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        e.Handled |= Cover.Keeps(e.Key);
    }

    private bool _offeredCorey;

    /// <summary>Most questions asked in the Discord have an answer here. Said once a start, and only while his answers can be seen.</summary>
    private void OnDiscord(object sender, RoutedEventArgs e)
    {
        var offer = !_offeredCorey && _model.CurrentPage != LauncherPage.Corey;
        _offeredCorey = true;
        if (offer && MessageDialog.Ask(this, "Got a question?", $"{(Parts.Look.Current.Corey ? "Corey" : "The launcher's own help")} can answer most things right here, without waiting: builds, bots, friends, servers, errors.",
            Parts.Look.Current.Corey ? "Ask Corey" : "Ask here", "Open the Discord", Parts.Look.Current.Corey ? "Corey" : "Ask"))
        {
            Parts.Help.Open();
            return;
        }

        _model.OpenLinkCommand.Execute(MainViewModel.DiscordUrl);
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    /// <summary>The size and maximized state the window was last closed at, held to the screen it opens on.</summary>
    private void ApplyWindowSize(LauncherSettings settings)
    {
        if (settings.WindowWidth >= MinWidth && settings.WindowHeight >= MinHeight)
        {
            Width = Math.Min(settings.WindowWidth, SystemParameters.WorkArea.Width);
            Height = Math.Min(settings.WindowHeight, SystemParameters.WorkArea.Height);
        }

        _maximized = settings.WindowMaximized;
        if (settings.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>
    /// What to remember at close: a normal window's size, or the restore size of a maximized or minimized one (the
    /// latter keeping whether it was maximized before it was minimized).
    /// </summary>
    internal static (double Width, double Height, bool Maximized) WindowCloseState(WindowState state, Rect restoreBounds, double actualWidth, double actualHeight, bool wasMaximized) =>
        state switch
        {
            WindowState.Normal => (actualWidth, actualHeight, false),
            WindowState.Maximized => (restoreBounds.Width, restoreBounds.Height, true),
            _ => (restoreBounds.Width, restoreBounds.Height, wasMaximized),
        };

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Parts.Welcome.AfterIntro(() =>
        {
            _model.PromptLocalHttps = ShowLocalHttpsPromptAsync;
            _model.TryPromptLocalHttps();
            _model.PromptFirewall = ShowFirewallPromptAsync;
            _model.TryPromptFirewall();
        });
    }

    /// <summary>
    /// Offers the Windows Firewall rules hosting for other PCs needs (Core-Backend #538). "Don't ask again" saves the
    /// setting off; the same setting is in Settings → Servers → Windows Firewall.
    /// </summary>
    private Task ShowFirewallPromptAsync(HostingFirewallStatus status)
    {
        if (FirewallPrompt.Ask(this, _model.Host, status))
        {
            var updated = SettingsStore.Clone(_model.Host.Settings);
            updated.AskToOpenFirewall = false;
            _model.Host.SaveSettings(updated);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// One prompt at startup while the local backend's current https root is untrusted or outdated (Core-Launcher
    /// #22). "Don't ask again" saves the setting off; the same setting is in Settings → Backend → Local https.
    /// </summary>
    private Task ShowLocalHttpsPromptAsync(LocalTrustStatus status)
    {
        if (LocalHttpsPrompt.Ask(this, _model.Host, status))
        {
            var updated = SettingsStore.Clone(_model.Host.Settings);
            updated.AskToTrustLocalHttps = false;
            _model.Host.SaveSettings(updated);
        }

        return Task.CompletedTask;
    }

    private const string IslandFilter = "Core island files (*.coreisland)|*.coreisland|All files (*.*)|*.*";

    private string? PickIslandSaveFile(string suggested)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export island",
            FileName = suggested,
            DefaultExt = Hosting.Backend.BackendIslands.FileExtension,
            Filter = IslandFilter,
            AddExtension = true,
            OverwritePrompt = true,
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? PickIslandOpenFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Import island", Filter = IslandFilter, CheckFileExists = true };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? PickFolder(string title)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    /// <summary>Closes and stops everything without the "close anyway?" question (the caller already asked).</summary>
    public void CloseWithoutAsking()
    {
        _asked = true;
        Close();
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closing)
        {
            return;
        }

        e.Cancel = true;
        if (_stopping)
        {
            return;
        }

        if (!_asked && _model.Host.GamesRunning &&
            !MessageDialog.Ask(this, "Close the launcher?", "This stops the game, the servers and the backend.", "Close", "Cancel", "Warning"))
        {
            return;
        }

        if (!_asked && !_model.LeaveSettings())
        {
            return;
        }

        _stopping = true;
        var (width, height, maximized) = WindowCloseState(WindowState, RestoreBounds, ActualWidth, ActualHeight, _maximized);
        _model.Host.SaveWindowSize(width, height, maximized);
        IsEnabled = false;
        Title = "Core Launcher (stopping…)";
        var music = Parts.Music.CloseAsync();
        try
        {
            await _model.Host.DisposeAsync();
            await music;
        }
        finally
        {
            _closing = true;
            // Close() must not run inside the Closing event: WPF keeps _isClosing set for the whole event, and
            // DisposeAsync finishes synchronously when nothing is running, so this second Close() ran while Closing
            // was still on the stack and threw "Cannot ... Close ... while a Window is closing" (Core-Launcher #29).
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(CloseAfterShutdown));
        }
    }

    private void CloseAfterShutdown()
    {
        try
        {
            Close();
        }
        catch (InvalidOperationException exception)
        {
            // Windows is shutting down, so the window is already closing: nothing left to do.
            Debug.WriteLine($"Close after shutdown: {exception.Message}");
        }
    }
}
