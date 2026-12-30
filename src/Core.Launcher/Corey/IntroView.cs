using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>The first intro over the whole window (<see cref="IntroPlan"/>). A click or any key ends it; the launcher loads on behind it.</summary>
internal sealed class IntroView : Grid
{
    private const int StormWidth = 192;
    private const int StormHeight = 108;

    private readonly AppActivity _activity;
    private readonly Action _done;
    private readonly Ticker _ticker;
    private readonly bool _still;
    private readonly Painter _sky, _weather;
    private readonly SpriteView _corey = new() { IsHitTestVisible = false, Visibility = Visibility.Hidden };
    private readonly BitmapSource _far = Picture("intro-clouds-far.png"), _near = Picture("intro-clouds-near.png"), _hills = Picture("intro-hills.png"), _bolts = Picture("intro-bolts.png");
    private readonly Image _flash;
    private readonly StackPanel _words;
    private IntroMoment _now;
    private double _ms;
    private string? _playing;

    public IntroView(AppActivity activity, Action openDiscord, Action done)
    {
        (_activity, _done, _still) = (activity, done, !activity.Animate);
        Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x04, 0x14));
        // Its own clicks, also in the strip that otherwise drags the window.
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(this, true);
        Focusable = true;
        FocusVisualStyle = null;
        System.Windows.Automation.AutomationProperties.SetName(this, "Welcome to Core. Press any key to go on.");

        var sky = Picture("intro-sky.png");
        _sky = new Painter((drawing, size) =>
        {
            var scale = Scale(size);
            drawing.DrawImage(sky, new Rect((size.Width - StormWidth * scale) / 2, size.Height - StormHeight * scale, StormWidth * scale, StormHeight * scale));
        });
        _flash = new Image { Source = Picture("intro-flash.png"), Stretch = Stretch.Fill, IsHitTestVisible = false };
        _weather = new Painter(PaintWeather);

        var link = new StackPanel { Orientation = Orientation.Horizontal, Children = { new PixelIcon { Kind = "Discord", Margin = new Thickness(0, 0, 9, 0) }, new TextBlock { Text = "discord.gg/coreuni" } } };
        var discord = new Button { Content = link, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0), FontSize = 14 };
        System.Windows.Automation.AutomationProperties.SetName(discord, "Join the Core Discord");
        discord.ToolTip = "Join the Core Discord";
        discord.Click += (_, _) => openDiscord();
        var title = new TextBlock { Text = "Welcome to Core", FontSize = 52, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        _words = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Children = { title, discord } };

        foreach (var layer in new UIElement[] { _sky, _flash, _weather, _corey, _words })
        {
            Children.Add(layer);
        }

        SizeChanged += (_, e) =>
        {
            _words.Margin = new Thickness(0, e.NewSize.Height * 0.17, 0, 0);
            var scale = Scale(e.NewSize);
            _corey.SetSize(scale);
            _corey.MoveTo(new Point(e.NewSize.Width / 2, e.NewSize.Height - 15 * scale));
        };
        MouseDown += (_, _) => End();
        _ticker = new Ticker(step => Show(_ms + step));
        Show(0);
    }

    public void Start()
    {
        _activity.Changed += Follow;
        Follow();
        Focus();
    }

    /// <summary>Puts the picture of one moment up; the clock and the page pictures use it.</summary>
    public void Show(double ms)
    {
        var before = (Pixel(_ms, 4), Pixel(_ms, 10), _now.Bolt);
        _ms = ms;
        _now = IntroPlan.At(ms, _still);
        if (ms >= IntroPlan.Length(_still))
        {
            End();
            return;
        }

        _sky.Opacity = _weather.Opacity = _now.Sky;
        _flash.Opacity = _now.Flash;
        _words.Opacity = _now.Words;
        _words.IsHitTestVisible = _now.Words > 0;
        Opacity = _now.Cover;
        // Only what changed is drawn again: most ticks move neither a cloud by a whole pixel nor him.
        if (before != (Pixel(_ms, 4), Pixel(_ms, 10), _now.Bolt))
        {
            _weather.InvalidateVisual();
        }

        if (_now.Anim is { } anim)
        {
            if (anim != _playing)
            {
                _playing = anim;
                _corey.Play(anim, _now.Since, again: true);
                _corey.Visibility = Visibility.Visible;
            }

            _corey.Update(ms);
        }
    }

    /// <summary>Any key ends it, except the ones that belong to Windows (Alt+F4) and Tab and Enter on the Discord link.</summary>
    public void OnKey(KeyEventArgs e)
    {
        if (e.Key is Key.System or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.Tab or Key.VolumeUp or Key.VolumeDown or Key.VolumeMute || (Keyboard.FocusedElement is Button && e.Key is Key.Enter or Key.Space))
        {
            return;
        }

        e.Handled = true;
        End();
    }

    public void End()
    {
        _ticker.Running = false;
        _activity.Changed -= Follow;
        _done();
    }

    // A minimized launcher waits; it goes on when it is looked at.
    private void Follow() => _ticker.Running = _activity.Awake;

    private int Pixel(double ms, double perSecond) => _still ? 0 : (int)(ms * perSecond / 1000);

    private double Scale(Size size)
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return Math.Max(1, Math.Ceiling(Math.Max(size.Height / StormHeight, size.Width / StormWidth) * dpi)) / dpi;
    }

    private void PaintWeather(DrawingContext drawing, Size size)
    {
        var scale = Scale(size);
        Tiles(drawing, size, _far, 0, Pixel(_ms, 4), scale);
        if (_now.Bolt is { } bolt)
        {
            var place = new Rect(size.Width / 2 + _now.BoltPlace * scale, size.Height - 113 * scale, 48 * scale, 96 * scale);
            drawing.PushClip(new RectangleGeometry(place));
            drawing.DrawImage(_bolts, new Rect(place.X - bolt * place.Width, place.Y, place.Width * 4, place.Height));
            drawing.Pop();
        }

        Tiles(drawing, size, _near, -12 * scale, Pixel(_ms, 10), scale);
        Tiles(drawing, size, _hills, size.Height - 26 * scale, 0, scale);
    }

    private static void Tiles(DrawingContext drawing, Size size, BitmapSource tile, double top, int moved, double scale)
    {
        var width = tile.PixelWidth * scale;
        for (var left = Math.Round(size.Width / 2 / scale) * scale - width / 2 - moved % tile.PixelWidth * scale - width; left < size.Width; left += width)
        {
            if (left + width > 0)
            {
                drawing.DrawImage(tile, new Rect(left, top, width, tile.PixelHeight * scale));
            }
        }
    }

    private static BitmapSource Picture(string file) => (BitmapSource)CoreySheet.Picture(file);
}
