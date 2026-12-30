using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Core.Launcher.Hosting.Components;

namespace Core.Launcher;

/// <summary>
/// "Updating Core Launcher" over the whole window, so that nobody wonders why the launcher closes (<see cref="UpdateNotice"/>
/// says when). The window behind it is hidden; what shows is one small picture of it, blurred once.
/// </summary>
public partial class UpdateCover : UserControl
{
    /// <summary>The picture's size against the window's, and the blur in the picture's pixels.</summary>
    private const double Scale = 0.25;
    private const double Blur = 7;

    private readonly IUiClock _clock = new UiClock();
    private readonly UpdateNotice _notice;
    private OwnUpdate? _update;
    private LauncherParts? _parts;
    private FrameworkElement? _content;
    private SpriteView? _corey;

    public UpdateCover()
    {
        InitializeComponent();
        _notice = new UpdateNotice(_clock);
        _notice.Changed += Refresh;
    }

    /// <param name="content">Everything of the window that it covers.</param>
    public void Attach(OwnUpdate update, LauncherParts parts, FrameworkElement content)
    {
        (_update, _parts, _content) = (update, parts, content);
        void Look() => Dispatcher.BeginInvoke(() => _notice.Follow(update));
        update.Changed += Look;
        update.Progressed += Look;
        update.Shown = () => Dispatcher.InvokeAsync(() =>
        {
            _notice.Follow(update);
            return _notice.ReadAsync();
        }).Task.Unwrap();
        // The start's update may already be on its way.
        content.Loaded += (_, _) => _notice.Follow(update);
    }

    /// <summary>Whether a key goes nowhere: only the card's own button takes any. Alt+F4 still closes.</summary>
    internal bool Keeps(Key key) => _notice.Visible && key is not Key.System && !(Later.IsVisible && key is Key.Tab or Key.Enter or Key.Space);

    /// <summary>For the page pictures.</summary>
    internal void Show(OwnUpdateStage stage, string version, int? percent, bool canGiveWay) => _notice.Follow(stage, version, percent, canGiveWay);

    private void Refresh()
    {
        if (_content is null || _parts is null)
        {
            return;
        }

        if (_notice.Visible && Visibility != Visibility.Visible)
        {
            // Without a size there is nothing to take a picture of yet; Loaded comes back here.
            if (_content.ActualWidth < 1 || _content.ActualHeight < 1)
            {
                return;
            }

            Open(_content, _parts);
        }
        else if (!_notice.Visible && Visibility == Visibility.Visible)
        {
            Close(_content, _parts);
        }

        if (!_notice.Visible)
        {
            return;
        }

        VersionLine.Text = $"Version {_notice.Version}";
        Bar.IsIndeterminate = _notice.Percent is null;
        Bar.Value = _notice.Percent ?? 0;
        Doing.Text = _notice.Percent is { } percent ? $"Downloading: {percent} %" : _update?.CanGiveWay == true ? "Downloading…" : "Installing…";
        Later.Visibility = _notice.MayLeave ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Open(FrameworkElement content, LauncherParts parts)
    {
        var moving = parts.Activity.Animate;
        // An open list or menu is a window of its own over this one, and closes when it loses the mouse.
        Mouse.Capture(null);
        Behind.Source = Blurred(content);
        parts.Activity.SetCovered(true);
        Visibility = Visibility.Visible;
        content.Visibility = Visibility.Hidden;
        Focus();
        ShowCorey(parts, moving);
        if (moving)
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(200)) { FillBehavior = FillBehavior.Stop });
        }

        // After the first drawing with it.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, _notice.Seen);
    }

    private void Close(FrameworkElement content, LauncherParts parts)
    {
        Visibility = Visibility.Collapsed;
        content.Visibility = Visibility.Visible;
        parts.Activity.SetCovered(false);
        Behind.Source = null;
        CoreyPlace.Children.Clear();
        _corey = null;
    }

    /// <summary>Corey at work, as he is beside the pages during an update.</summary>
    private void ShowCorey(LauncherParts parts, bool moving)
    {
        CoreyPlace.Children.Clear();
        _corey = null;
        CoreyPlace.Visibility = parts.Look.Current.Corey ? Visibility.Visible : Visibility.Collapsed;
        if (!parts.Look.Current.Corey)
        {
            return;
        }

        var corey = _corey = new SpriteView(3, glow: false);
        corey.Wear(parts.Wardrobe.Pieces, Now);
        corey.Play("build", Now);
        CoreyPlace.Children.Add(corey);
        corey.MoveTo(new Point(CoreyPlace.Width / 2, CoreyPlace.Height));
        if (moving)
        {
            Move(corey);
        }
    }

    private double Now => _clock.Now.TotalMilliseconds;

    private void Move(SpriteView corey)
    {
        if (corey == _corey)
        {
            _clock.After(TimeSpan.FromMilliseconds(Math.Clamp(corey.Update(Now) - Now, 30, 1000)), () => Move(corey));
        }
    }

    /// <summary>
    /// The blur is drawn into the picture: as an effect on the screen it would be made anew with every step of the progress
    /// bar over it. Drawn larger than the picture, because it fades out at the edges.
    /// </summary>
    private static RenderTargetBitmap Blurred(FrameworkElement content)
    {
        var (width, height) = (Math.Max(1, (int)(content.ActualWidth * Scale)), Math.Max(1, (int)(content.ActualHeight * Scale)));
        var small = new RenderTargetBitmap(width, height, 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        small.Render(content);
        var drawn = new DrawingVisual { Effect = new BlurEffect { Radius = Blur, RenderingBias = RenderingBias.Performance } };
        using (var drawing = drawn.RenderOpen())
        {
            drawing.DrawImage(small, new Rect(-Blur, -Blur, width + 2 * Blur, height + 2 * Blur));
        }

        var blurred = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        blurred.Render(drawn);
        blurred.Freeze();
        return blurred;
    }

    private void OnLater(object sender, RoutedEventArgs e) => _update?.GiveWay();

    private void OnMinimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(Window.GetWindow(this)!);

    private void OnClose(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();
}
