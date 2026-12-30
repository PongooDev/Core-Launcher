using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// What fills the window behind the pages, bottom to top: the theme's storm or a picture with the theme's tint, the overlay,
/// and a nearly black cover that hides each change of picture. The cover is what fades, so the overlay dims with the
/// picture and nothing has to be blended twice. Nothing is timed while the launcher isn't being looked at.
/// </summary>
public sealed class Backdrop : IBackdrop
{
    /// <summary>How much of the overlay shows: just there, on the brightest picture too.</summary>
    public const double OverlayOpacity = 0.07;

    /// <summary>How dark it gets between two pictures.</summary>
    public const double Darkest = 0.95;

    public static readonly TimeSpan PictureStays = TimeSpan.FromSeconds(30);

    /// <summary>After a pause a picture stays at least this long, however little was left.</summary>
    public static readonly TimeSpan AtLeast = TimeSpan.FromSeconds(3);

    public static readonly TimeSpan FadeOut = TimeSpan.FromSeconds(2.2);
    public static readonly TimeSpan FadeIn = TimeSpan.FromSeconds(2.8);

    private static readonly Color NearBlack = Color.FromRgb(6, 3, 11);

    private readonly LookStore _look;
    private readonly AppActivity _activity;
    private readonly IUiClock _clock;
    private readonly IReadOnlyList<string> _names;
    private readonly Func<string, double, BitmapSource?> _load;
    private readonly Random _random;
    private readonly Image _storm = Layer();
    private readonly Image _picture = Layer();
    private readonly ScaleTransform _zoom = new(1, 1);
    private readonly Rectangle _tint = new();
    private readonly Rectangle _cover = new() { Fill = Frozen(NearBlack), Opacity = 0 };
    private readonly Image? _overlay;
    private BitmapSource? _lines;
    private GradientTheme? _theme;
    private bool _stormShown;
    private IDisposable? _step;

    /// <summary>When the picture is due to change, while <see cref="_step"/> waits for it; and what was left at a pause.</summary>
    private TimeSpan _due;
    private TimeSpan _left = PictureStays;
    private int _turn;
    private string? _coming;

    /// <summary>Ends a fade that is under way, for when nothing may move any more.</summary>
    private Action? _finish;

    public Backdrop(LookStore look, AppActivity activity)
        : this(look, activity, new UiClock(), Pictures.Names, Pictures.Load, Random.Shared)
    {
        _overlay = Layer();
        _overlay.Opacity = OverlayOpacity;
        ((Grid)View).Children.Insert(3, _overlay);
        ShowOverlay(activity.Animate);
    }

    private async void ShowOverlay(bool later)
    {
        _lines = later ? await Task.Run(() => Pictures.Load("overlay.png", 0)) : Pictures.Load("overlay.png", 0);
        DrawOverlay();
    }

    /// <summary>The lines in the theme's light colour. Painted into the picture once a theme: a mask would be blended at every draw.</summary>
    private void DrawOverlay()
    {
        if (_overlay is not null && _lines is not null)
        {
            _overlay.Source = Pictures.Painted(_lines, _theme!.Lines);
        }
    }

    internal Backdrop(LookStore look, AppActivity activity, IUiClock clock, IReadOnlyList<string> names, Func<string, double, BitmapSource?> load, Random random)
    {
        (_look, _activity, _clock, _names, _load, _random) = (look, activity, clock, names, load, random);
        _picture.RenderTransform = _zoom;
        _picture.RenderTransformOrigin = new Point(0.5, 0.5);
        View = new Grid { Children = { _storm, _picture, _tint, _cover }, Background = Frozen(NearBlack), IsHitTestVisible = false, ClipToBounds = true };
        look.Changed += Follow;
        activity.Changed += OnActivity;
        Follow();
    }

    public FrameworkElement View { get; }

    /// <summary>The picture shown, or null: the storm.</summary>
    internal string? Shown { get; private set; }

    /// <summary>What the cover is, or is going to.</summary>
    internal double Cover { get; private set; }

    private bool WantsPictures => _look.Current.Pictures && _names.Count > 0;

    public void Next()
    {
        // One change at a time: a second click during a fade is the same wish.
        if (Shown is not null && _coming is null && Shuffle.Next(_names, Shown, _random) is { } name && name != Shown)
        {
            Change(name);
        }
    }

    /// <summary>The settings changed: the theme, the pictures' switch, or something of no interest here.</summary>
    private void Follow()
    {
        var theme = GradientTheme.Of(_look.Current);
        var newTheme = theme != _theme;
        if (newTheme)
        {
            _theme = theme;
            Themes.Apply(theme);
            _tint.Fill = Tint(theme);
            DrawOverlay();
        }

        if (WantsPictures)
        {
            if (Shown is null && _coming is null)
            {
                Open();
            }
        }
        else if (Shown is not null || _coming is not null || !_stormShown || newTheme)
        {
            Stop();
            ShowStorm(theme);
        }
    }

    private void Open()
    {
        // The first one never is what the launcher opened with last time.
        var name = Shuffle.Next(_names, _look.Current.LastPicture, _random)!;
        _coming = name;
        _look.Change(look => look.LastPicture = name);
        CoverTo(1, TimeSpan.Zero);
        Load(name, picture =>
        {
            Show(name, picture);
            Uncover();
        });
    }

    private void Change(string name)
    {
        _step?.Dispose();
        _step = null;
        _coming = name;
        Load(name, picture =>
        {
            if (!_activity.Animate)
            {
                Show(name, picture);
                Uncover();
                return;
            }

            CoverTo(Darkest, FadeOut);
            _step = _clock.After(FadeOut, () =>
            {
                Show(name, picture);
                Uncover();
            });
            _finish = () =>
            {
                Show(name, picture);
                Uncover();
            };
        });
    }

    /// <summary>Off the UI thread while things move; at once when they don't, so a still page is never half there.</summary>
    private async void Load(string name, Action<BitmapSource> done)
    {
        var turn = ++_turn;
        var width = Width();
        var picture = _activity.Animate ? await Task.Run(() => _load(name, width)) : _load(name, width);
        if (turn != _turn)
        {
            return;
        }

        if (picture is not null)
        {
            done(picture);
        }
        else if (Shown is null)
        {
            _coming = null;
            ShowStorm(_theme!);
        }
        else
        {
            _coming = null;
            Wait();
        }
    }

    /// <summary>The pixels a picture needs to fill the window.</summary>
    private double Width()
    {
        if (View.ActualWidth <= 0)
        {
            return 0;
        }

        return Math.Max(View.ActualWidth, View.ActualHeight * 16 / 9) * VisualTreeHelper.GetDpi(View).DpiScaleX;
    }

    private void Show(string name, BitmapSource picture)
    {
        _finish = null;
        _coming = null;
        Shown = name;
        _picture.Source = picture;
        _tint.Visibility = Visibility.Visible;
        _storm.Source = null;
        _stormShown = false;
    }

    private void ShowStorm(GradientTheme theme)
    {
        Shown = null;
        _picture.Source = null;
        _tint.Visibility = Visibility.Collapsed;
        _storm.Source = StormPainter.Paint(theme);
        _stormShown = true;
        CoverTo(0, TimeSpan.Zero);
    }

    private void Uncover()
    {
        if (_activity.Animate)
        {
            // It settles into place while it comes up; standing still, it costs nothing.
            var settle = Animation(1.04, 1, FadeIn + TimeSpan.FromSeconds(1.2));
            _zoom.BeginAnimation(ScaleTransform.ScaleXProperty, settle);
            _zoom.BeginAnimation(ScaleTransform.ScaleYProperty, settle);
        }

        CoverTo(0, _activity.Animate ? FadeIn : TimeSpan.Zero);
        Wait();
    }

    private void Wait()
    {
        _step?.Dispose();
        _step = null;
        _left = PictureStays;
        GoOn();
    }

    private void GoOn()
    {
        if (_activity.Animate && Shown is not null)
        {
            _due = _clock.Now + _left;
            _step = _clock.After(_left, Next);
        }
    }

    private void OnActivity()
    {
        if (_activity.Animate)
        {
            // Only after a pause: this comes with every change of focus too, and those must not start the wait again.
            if (_step is null && _coming is null)
            {
                GoOn();
            }

            return;
        }

        if (_step is not null && _coming is null)
        {
            var left = _due - _clock.Now;
            _left = left > AtLeast ? left : AtLeast;
        }

        _step?.Dispose();
        _step = null;
        if (_finish is { } finish)
        {
            finish();
        }
        else if (_coming is null)
        {
            CoverTo(0, TimeSpan.Zero);
        }

        _zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    private void Stop()
    {
        ++_turn;
        _step?.Dispose();
        _step = null;
        _finish = null;
        _coming = null;
    }

    private void CoverTo(double opacity, TimeSpan time)
    {
        var from = _cover.Opacity;
        Cover = opacity;
        _cover.Opacity = opacity;
        _cover.BeginAnimation(UIElement.OpacityProperty, time > TimeSpan.Zero ? Animation(from, opacity, time) : null);
    }

    private static DoubleAnimation Animation(double from, double to, TimeSpan time)
    {
        var animation = new DoubleAnimation(from, to, time) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop };
        Timeline.SetDesiredFrameRate(animation, 30);
        return animation;
    }

    /// <summary>The theme over the picture: enough to read the pages by, more at the menu and the bottom.</summary>
    private static LinearGradientBrush Tint(GradientTheme theme)
    {
        static Color At(double alpha, Color color) => Color.FromArgb((byte)(alpha * 255), color.R, color.G, color.B);
        var tint = new LinearGradientBrush(
            [
                new GradientStop(At(0.72, theme.Night), 0),
                new GradientStop(At(0.57, Themes.Mix(theme.Night, theme.Shadow, 0.6)), 0.45),
                new GradientStop(At(0.62, theme.Night), 1),
            ],
            new Point(0, 0.1), new Point(1, 0.9));
        tint.Freeze();
        return tint;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Image Layer()
    {
        var image = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }
}
