using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// The first start: puts the intro, the question and the tour over the window when <see cref="WelcomeFlow"/> says so and
/// takes them away after. While one of them is up it draws Corey itself and his own layer is hidden.
/// </summary>
public sealed class Welcome
{
    private readonly LauncherParts _parts;
    private readonly MainViewModel _model;
    private readonly List<Action> _afterIntro = [];
    private Window? _window;
    private Panel? _root;
    private UIElement? _stage;
    private IInputElement? _focusBefore;
    private IntroView? _intro;
    private TourView? _tour;

    public Welcome(LauncherParts parts, MainViewModel model)
    {
        (_parts, _model) = (parts, model);
        Flow = new WelcomeFlow(parts.Look, TourPlan.Stops.Count);
        Flow.Changed += Show;
    }

    public WelcomeFlow Flow { get; }

    /// <summary>What is up now, for the page pictures.</summary>
    internal IntroView? Intro => _intro;

    internal TourView? Tour => _tour;

    /// <summary>Where the question or the tour last had him standing, in the window's units.</summary>
    public Point? Feet { get; private set; }

    /// <param name="root">The window's grid: what is added last lies over everything.</param>
    /// <param name="stage">Corey's own layer.</param>
    public void Attach(Window window, Panel root, UIElement stage)
    {
        (_window, _root, _stage) = (window, root, stage);
        // Before the first picture of the window, so the launcher doesn't flash up before the intro. Pages drawn without a
        // window never get here.
        window.SourceInitialized += (_, _) => Flow.Open();
        window.ContentRendered += (_, _) => Watch();
        window.PreviewKeyDown += (_, e) =>
        {
            _intro?.OnKey(e);
            if (!e.Handled)
            {
                _tour?.OnKey(e);
            }
        };
        window.Closed += (_, _) =>
        {
            // Nothing that waited may open on a closed window.
            _afterIntro.Clear();
            Flow.Skip();
        };
    }

    /// <summary>Runs now, or when the intro is over: the first start's Windows prompts wait for it.</summary>
    public void AfterIntro(Action action)
    {
        if (Flow.Step == WelcomeStep.Intro)
        {
            _afterIntro.Add(action);
        }
        else
        {
            action();
        }
    }

    /// <summary>On Home: that is where it ends.</summary>
    public void PlayIntro()
    {
        if (ToHome())
        {
            Flow.PlayIntro();
        }
    }

    public void StartTour()
    {
        if (ToHome())
        {
            Flow.StartTour();
        }
    }

    /// <summary>Nothing installs, fails, starts or runs, and Home is showing. A missing build is no failure: the tour begins with it.</summary>
    internal static bool IsQuiet(LauncherPage page, bool busy, bool installing, bool backendRunning, bool failed, bool gameRunning) =>
        page == LauncherPage.Home && !busy && !installing && backendRunning && !failed && !gameRunning;

    /// <summary>Looks for the moment to ask, from the launcher's own changes; once answered it stops listening.</summary>
    private void Watch()
    {
        if (!Flow.Asks)
        {
            return;
        }

        _model.PropertyChanged += OnModel;
        Consider();
    }

    private void OnModel(object? sender, PropertyChangedEventArgs e)
    {
        if (!Flow.Asks)
        {
            _model.PropertyChanged -= OnModel;
        }
        else if (e.PropertyName is nameof(MainViewModel.Status) or nameof(MainViewModel.StatusBrush) or nameof(MainViewModel.Busy) or nameof(MainViewModel.Message)
            or nameof(MainViewModel.CurrentPage) or nameof(MainViewModel.BackendRunning) or nameof(MainViewModel.AnyClientRunning))
        {
            Consider();
        }
    }

    // After the change it came from: the model may set several of these in a row.
    private void Consider() => _window?.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
    {
        if (!Flow.Asks || _window is not { } window)
        {
            return;
        }

        var missing = _model.SelectedBuild is null;
        var failed = _model.Message.Length > 0 || (!missing && (_model.HasStatusAction || ReferenceEquals(_model.StatusBrush, window.TryFindResource("BadBrush"))));
        var prompted = window.OwnedWindows.Count > 0;
        if (!prompted && IsQuiet(_model.CurrentPage, _model.Busy, _model.Host.CheckingForUpdates, _model.BackendRunning, failed, _model.AnyClientRunning))
        {
            Flow.Quiet();
        }
        else
        {
            Flow.Disturbed();
        }
    });

    private bool ToHome()
    {
        // Settings may ask about unsaved changes first, and the player may stay there.
        _model.CurrentPage = LauncherPage.Home;
        return _model.CurrentPage == LauncherPage.Home;
    }

    private void Show()
    {
        if (_root is null || _window is null)
        {
            return;
        }

        if (Flow.Step != WelcomeStep.Intro && _intro is { } intro)
        {
            _intro = null;
            intro.Stop();
            _root.Children.Remove(intro);
            foreach (var action in _afterIntro.ToArray())
            {
                _window.Dispatcher.BeginInvoke(DispatcherPriority.Background, action);
            }

            _afterIntro.Clear();
            GiveFocusBack();
            Consider();
        }

        if (Flow.Step is not (WelcomeStep.Question or WelcomeStep.Tour) && _tour is { } tour)
        {
            _tour = null;
            Feet = tour.Feet;
            tour.Stop();
            _root.Children.Remove(tour);
            GiveFocusBack();
        }

        if (Flow.Step == WelcomeStep.Intro && _intro is null)
        {
            _focusBefore = Keyboard.FocusedElement;
            _intro = new IntroView(_parts.Activity, _parts.Wardrobe.Pieces, () => _parts.Music.ToBeat, () => _model.OpenLinkCommand.Execute(MainViewModel.DiscordUrl), landed =>
            {
                Feet = landed ? Landing() : Feet;
                Flow.IntroOver();
            }) { Landing = Landing };
            Add(_intro);
            _intro.Start();
        }
        else if (Flow.Step is WelcomeStep.Question or WelcomeStep.Tour)
        {
            if (_tour is null)
            {
                _focusBefore = Keyboard.FocusedElement;
                _tour = new TourView(Flow, _parts.Activity, _parts.Look.Current.Corey, _parts.Wardrobe.Pieces, Find, Home);
                Add(_tour);
                _root.UpdateLayout();
                _tour.Start();
            }

            _tour.Refresh();
        }

        _stage!.Visibility = Flow.Step == WelcomeStep.Nothing ? Visibility.Visible : Visibility.Hidden;
    }

    private void Add(FrameworkElement view)
    {
        Panel.SetZIndex(view, 100);
        _root!.Children.Add(view);
    }

    private void GiveFocusBack()
    {
        _focusBefore?.Focus();
        _focusBefore = null;
    }

    private Rect? Find(string name) => Spots(_root!).Where(element => Spot.GetTour(element) == name).Select(Bounds).FirstOrDefault(bounds => bounds is not null);

    /// <summary>His free place on Home; while the bar has none, the big button.</summary>
    private Rect? Home()
    {
        if (Spots(_root!).FirstOrDefault(element => Spot.GetName(element) == "home.bar") is not { } bar || Bounds(bar) is not { } bounds)
        {
            return Find("play");
        }

        var room = Spot.GetRoom(bar);
        return new Rect(bounds.Left + bounds.Width * room.X, bounds.Top, bounds.Width * (room.Y - room.X), bounds.Height);
    }

    /// <summary>Where the intro's leap ends; null when he isn't to be seen.</summary>
    private Point? Landing() => _parts.Look.Current.Corey && Home() is { } home ? new Point(Math.Round(home.Left + home.Width / 2), home.Top) : null;

    private Rect? Bounds(FrameworkElement element) => element is { ActualWidth: > 0, ActualHeight: > 0 }
        ? element.TransformToAncestor(_root!).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight))
        : null;

    /// <summary>Every shown element that is marked for him.</summary>
    private static IEnumerable<FrameworkElement> Spots(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); ++index)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is UIElement { Visibility: not Visibility.Visible })
            {
                continue;
            }

            if (child is FrameworkElement element && (Spot.GetTour(element) is not null || Spot.GetName(element) is not null))
            {
                yield return element;
            }

            foreach (var nested in Spots(child))
            {
                yield return nested;
            }
        }
    }
}
