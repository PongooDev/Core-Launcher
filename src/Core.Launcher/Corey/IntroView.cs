using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>
/// The first intro over the whole window (<see cref="IntroPlan"/>). A click or any key ends it; the launcher loads on behind
/// it. Its pictures (tools/corey/intro.py) are read when it is made and go with it.
/// </summary>
internal sealed class IntroView : Grid
{
    /// <summary>The scene's pixels: at least this much fits, and no window shows more.</summary>
    private const int SceneWidth = 256, SceneHeight = 160;

    /// <summary>The ground he stands on, from the bottom.</summary>
    private const int Ground = 15;

    private const int Drops = 70, Motes = 16, LetterWide = 28, LetterTall = 32;

    private static readonly Color Night = Color.FromRgb(18, 7, 32);

    private static readonly Brush Rain = Brush(0x50, 0xB4, 0x8C, 0xE6), Mote = Brush(0xB0, 0xE8, 0x45, 0xFF), Earth = Brush(0xFF, 22, 9, 40),
        Dust = Brush(0xFF, 0xB4, 0x8C, 0xE6), White = Brush(0xFF, 0xFF, 0xF0, 0xFF), Magenta = Brush(0xFF, 0xE8, 0x45, 0xFF), Green = Brush(0xFF, 0, 230, 164), Light = Brush(0xFF, 120, 255, 214);

    private readonly AppActivity _activity;
    private readonly Action<bool> _done;
    private readonly Func<double?> _beat;
    private readonly IReadOnlyList<string> _pieces;
    private readonly Ticker _ticker;
    private readonly bool _still;
    private readonly Grid _storm = new() { Background = new SolidColorBrush(Night) };
    private readonly Painter _scene, _front, _edge;
    private readonly SpriteView _corey = new() { IsHitTestVisible = false, Visibility = Visibility.Hidden };
    private readonly BitmapSource _sky = Picture("sky"), _far = Picture("clouds-far"), _lit = Picture("clouds-lit"), _near = Picture("clouds-near"), _hills = Picture("far"), _wood = Picture("mid"),
        _ground = Picture("near"), _bus = Picture("bus"), _letters = Picture("letters"), _bolt = Picture("bolt");
    private readonly ImageSource _glow = CoreySheet.Picture("glow.png");
    private readonly Image _flash = new() { Source = Picture("flash"), Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly StackPanel _words;
    private IntroMoment _now;
    private double _strike = IntroPlan.Strike;
    private double _ms;
    private double _unit = 1, _dpi = 1;
    private string? _playing;

    /// <param name="beat">How long until the music's first strong beat, in ms; null without one.</param>
    /// <param name="done">The intro is over; true when he has landed on <see cref="Landing"/>.</param>
    public IntroView(AppActivity activity, IReadOnlyList<string> pieces, Func<double?> beat, Action openDiscord, Action<bool> done)
    {
        (_activity, _pieces, _beat, _done, _still) = (activity, pieces, beat, done, !activity.Animate);
        // Its own clicks, also in the strip that otherwise drags the window.
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(this, true);
        Focusable = true;
        FocusVisualStyle = null;
        System.Windows.Automation.AutomationProperties.SetName(this, "Welcome to Core. Press any key to go on.");
        _scene = new Painter(PaintScene);
        _front = new Painter(PaintFront);
        _edge = new Painter(PaintEdge);

        var link = new StackPanel { Orientation = Orientation.Horizontal, Children = { new PixelIcon { Kind = "Discord", Margin = new Thickness(0, 0, 9, 0) }, new TextBlock { Text = "discord.gg/coreuni" } } };
        var discord = new Button { Content = link, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0), FontSize = 15 };
        System.Windows.Automation.AutomationProperties.SetName(discord, "Join the Core Discord");
        discord.ToolTip = "Join the Core Discord";
        discord.Click += (_, _) => openDiscord();
        var title = new TextBlock { Text = "Welcome to Core", FontSize = 34, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        _words = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Children = { title, discord } };
        var skip = new Button { Content = "Skip", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 20, 18), Opacity = 0.8 };
        skip.Click += (_, _) => End(false);

        foreach (var layer in new UIElement[] { _scene, _flash, _front, _words, skip })
        {
            _storm.Children.Add(layer);
        }

        // He is over the storm, so he stays when it opens.
        Children.Add(_storm);
        Children.Add(_edge);
        Children.Add(_corey);

        SizeChanged += (_, _) =>
        {
            Measure();
            Show(_ms);
        };
        MouseDown += (_, _) => End(false);
        _ticker = new Ticker(step => Show(_ms + step));
        Show(0);
    }

    /// <summary>Where he stands on Home, in the window's units; null while he has no place there: he leaps out of the window.</summary>
    public Func<Point?> Landing { get; init; } = () => null;

    public void Start()
    {
        _activity.Changed += Follow;
        Follow();
        Focus();
    }

    /// <summary>Puts the picture of one moment up; the clock and the page pictures use it.</summary>
    public void Show(double ms)
    {
        if (!_still && _ms < IntroPlan.Decides && ms <= IntroPlan.Decides && _beat() is { } beat)
        {
            _strike = IntroPlan.StrikeFor(ms, beat);
        }

        _ms = ms;
        _now = IntroPlan.At(ms, _still, _strike);
        if (ms >= IntroPlan.Length(_still, _strike))
        {
            End(!_still);
            return;
        }

        _scene.Opacity = _front.Opacity = _now.Sky;
        _flash.Opacity = _now.Flash;
        _words.Opacity = _now.Words;
        _words.IsHitTestVisible = _now.Words > 0;
        _scene.InvalidateVisual();
        _front.InvalidateVisual();
        Place();
        Open();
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
        End(false);
    }

    /// <summary>Stops the clock; what is shown stays until it is taken away.</summary>
    public void Stop()
    {
        _ticker.Running = false;
        _activity.Changed -= Follow;
    }

    private void End(bool landed)
    {
        Stop();
        _done(landed);
    }

    // A minimized launcher waits; it goes on when it is looked at.
    private void Follow() => _ticker.Running = _activity.Awake;

    private void Measure()
    {
        _dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _unit = Math.Max(1, Math.Ceiling(Math.Max(ActualHeight / SceneHeight, ActualWidth / SceneWidth) * _dpi)) / _dpi;
        _words.Margin = new Thickness(0, LettersTop + (LetterTall + 1) * _unit, 0, 0);
    }

    private double LettersTop => Snap(ActualHeight * 0.13);

    private double Snap(double units) => Math.Round(units * _dpi) / _dpi;

    /// <summary>A place in the scene as one in the window.</summary>
    private Point At(double x, double up)
    {
        var (joltX, joltY) = _still ? (0, 0) : IntroPlan.Jolt(_ms, _strike);
        return new(Snap(ActualWidth / 2 + x * _unit) + joltX / _dpi, Snap(ActualHeight - (Ground + up) * _unit) + joltY / _dpi);
    }

    private void Place()
    {
        if (_now.Anim is not { } anim)
        {
            return;
        }

        var foot = At(_now.X, _now.Y);
        var size = _now.Size * _unit;
        if (_now.Leave > 0)
        {
            var to = Landing() ?? new Point(ActualWidth / 2 + 60, -80);
            // Up first, whatever the way, then down onto his place.
            var top = Math.Min(foot.Y, to.Y) - ActualHeight * 0.16;
            var (from, part) = (foot, _now.Leave);
            foot = new(from.X + (to.X - from.X) * part, (1 - part) * (1 - part) * from.Y + 2 * part * (1 - part) * (2 * top - (from.Y + to.Y) / 2) + part * part * to.Y);
            size += (3 - size) * part;
        }

        if (Math.Max(1, Math.Round(size * _dpi)) / _dpi != _corey.Unit)
        {
            _corey.SetSize(size);
        }

        if (anim != _playing)
        {
            _playing = anim;
            _corey.Visibility = Visibility.Visible;
            _corey.Play(anim, _now.Since, again: true);
        }

        if (_corey.Pieces.Count == 0 && _pieces.Count > 0 && (_still ? anim == "idle" : _ms >= _strike + IntroPlan.Shake))
        {
            _corey.Wear(_pieces, _ms);
        }

        _corey.Update(_ms);
        _corey.MoveTo(foot);
    }

    private void PaintScene(DrawingContext drawing, Size size)
    {
        drawing.DrawImage(_sky, new Rect(Snap((size.Width - SceneWidth * _unit) / 2), size.Height - SceneHeight * _unit, SceneWidth * _unit, SceneHeight * _unit));
        var drift = _still ? 0 : _ms / 1000;
        Tiles(drawing, size, _far, 0, drift * 4);
        if (_now.Distant > 0)
        {
            drawing.PushOpacity(_now.Distant);
            Tiles(drawing, size, _lit, 0, drift * 4);
            drawing.Pop();
        }

        if (_now.Bus is { } bus)
        {
            // Where he stands in it is 10 right of its picture's left edge and 23 down.
            Cell(drawing, _bus, (int)(_ms / 110) % 2, 32, 32, At(bus.X - 10, bus.Y + 23), 1);
        }

        Island(drawing, _hills, 9);
        Island(drawing, _wood, 21);
        Tiles(drawing, size, _near, -8 * _unit, drift * 11);
        if (_now.Bolt > 0)
        {
            Cell(drawing, _bolt, 0, 170, 146, At(-85, 144), _now.Bolt);
        }

        Island(drawing, _ground, 41);
        // Under the picture's edge while the ground jolts.
        drawing.DrawRectangle(Earth, null, new Rect(0, size.Height - 2 * _unit, size.Width, 2 * _unit));
        if (_now.Glow > 0)
        {
            var light = 150 * _unit;
            var at = At(0, 22);
            drawing.PushOpacity(_now.Glow);
            drawing.DrawImage(_glow, new Rect(at.X - light / 2, at.Y - light / 2, light, light));
            drawing.DrawImage(_glow, new Rect(at.X - light / 3, at.Y - light / 3, light / 1.5, light / 1.5));
            drawing.Pop();
        }
    }

    private void PaintFront(DrawingContext drawing, Size size)
    {
        if (!_still)
        {
            PaintWeather(drawing, size);
            PaintLanding(drawing);
            Sparks(drawing, _ms - _strike, 18, 70, 6, Magenta, White);
            Sparks(drawing, _ms - _strike - IntroPlan.Burst, 34, 92, 22, Green, Light);
        }

        var left = Snap((size.Width - 4 * LetterWide * _unit) / 2);
        for (var letter = 0; letter < 4; ++letter)
        {
            var (up, shows) = _still ? (0, _now.Words) : IntroPlan.Letter(_ms, _strike, letter);
            if (shows > 0)
            {
                Cell(drawing, _letters, letter, LetterWide, LetterTall, new Point(left + letter * LetterWide * _unit, LettersTop - Snap(up * _unit)), shows);
            }
        }
    }

    private void PaintWeather(DrawingContext drawing, Size size)
    {
        for (var drop = 0; drop < Drops; ++drop)
        {
            var speed = 130 + 90 * Chance(drop, 1);
            var fallen = Chance(drop, 2) * SceneHeight + speed * _ms / 1000;
            var x = Wrap(Chance(drop, 3) * SceneWidth - fallen * 0.3, SceneWidth) - SceneWidth / 2d;
            var y = fallen % SceneHeight;
            for (var part = 0; part < 2; ++part)
            {
                Dot(drawing, Rain, new Point(Snap(size.Width / 2 + (x - part) * _unit), Snap((y + part * 3) * _unit)), 1, 3);
            }
        }

        for (var mote = 0; mote < Motes; ++mote)
        {
            var rise = Chance(mote, 4) * 90 + _ms / 1000 * (4 + 7 * Chance(mote, 5));
            var x = Wrap(Chance(mote, 6) * SceneWidth + _ms / 1000 * 6 + 4 * Math.Sin(_ms / 700 + mote), SceneWidth) - SceneWidth / 2d;
            drawing.PushOpacity(0.35 + 0.35 * Math.Sin(_ms / 380 + mote * 1.7));
            Dot(drawing, Mote, At(x, rise % 90), 1, 1);
            drawing.Pop();
        }

        // Far off he is a green spark with a tail.
        if (_ms - _strike is >= IntroPlan.Jump and < IntroPlan.Glide + 250)
        {
            for (var tail = 1; tail <= 7; ++tail)
            {
                var then = IntroPlan.At(_ms - tail * 38, false, _strike);
                if (then.Anim is not null)
                {
                    drawing.PushOpacity(0.7 - tail * 0.09);
                    Dot(drawing, Green, At(then.X, then.Y + 3), tail < 3 ? 2 : 1, tail < 3 ? 2 : 1);
                    drawing.Pop();
                }
            }
        }
    }

    /// <summary>A ring of dust running outwards over the ground.</summary>
    private void PaintLanding(DrawingContext drawing)
    {
        var part = (_ms - _strike) / 850;
        if (part is <= 0 or >= 1)
        {
            return;
        }

        var wide = 10 + 78 * (1 - (1 - part) * (1 - part));
        drawing.PushOpacity(1 - part * part);
        for (var dot = 0; dot < 40; ++dot)
        {
            var angle = dot * Math.PI / 20 + Chance(dot, 7) * 0.12;
            var reach = wide * (0.86 + 0.2 * Chance(dot, 8));
            Dot(drawing, dot % 4 == 0 ? White : Dust, At(Math.Cos(angle) * reach, 1 - Math.Sin(angle) * reach * 0.13 + 5 * part * Chance(dot, 9)), part < 0.45 ? 2 : 1, part < 0.45 ? 2 : 1);
        }

        drawing.Pop();
    }

    private void Sparks(DrawingContext drawing, double since, int count, double fast, double from, Brush one, Brush other)
    {
        if (since is < 0 or > 900)
        {
            return;
        }

        var time = since / 1000;
        for (var spark = 0; spark < count; ++spark)
        {
            var angle = Math.PI * (spark + 0.5 * Chance(spark, 10)) / count * (from > 10 ? 2 : 1);
            var speed = fast * (0.5 + 0.6 * Chance(spark, 11));
            var up = from + Math.Sin(angle) * speed * time - 95 * time * time;
            if (up > -2 && since < 500 + 400 * Chance(spark, 12))
            {
                Dot(drawing, spark % 3 == 0 ? other : one, At(Math.Cos(angle) * speed * time, up), since < 280 ? 2 : 1, since < 280 ? 2 : 1);
            }
        }
    }

    /// <summary>Cuts the hole through which Home shows: a circle of whole scene pixels around him.</summary>
    private void Open()
    {
        if (_now.Open <= 0)
        {
            _storm.Clip = null;
            return;
        }

        var hole = Circle(0);
        hole.Freeze();
        _storm.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)), hole);
        _edge.InvalidateVisual();
    }

    private void PaintEdge(DrawingContext drawing, Size size)
    {
        if (_now.Open > 0)
        {
            drawing.DrawGeometry(Magenta, null, new CombinedGeometry(GeometryCombineMode.Exclude, Circle(2), Circle(0)));
        }
    }

    private StreamGeometry Circle(int more)
    {
        var center = new Point(_corey.Foot.X, _corey.Foot.Y - 12 * _corey.Unit);
        var (right, down) = (Math.Max(center.X, ActualWidth - center.X), Math.Max(center.Y, ActualHeight - center.Y));
        var radius = (int)(_now.Open * (Math.Sqrt(right * right + down * down) / _unit + 3)) + 6 + more;
        var (left, top) = (Snap(center.X), Snap(center.Y));
        var geometry = new StreamGeometry();
        using var draw = geometry.Open();
        var started = false;
        foreach (var side in new[] { 1, -1 })
        {
            for (var step = 0; step < radius * 2; ++step)
            {
                var row = side > 0 ? step - radius : radius - 1 - step;
                var half = Math.Round(Math.Sqrt(radius * radius - (row + 0.5) * (row + 0.5))) * side * _unit;
                foreach (var y in side > 0 ? new[] { row, row + 1 } : [row + 1, row])
                {
                    var point = new Point(left + half, top + y * _unit);
                    if (started)
                    {
                        draw.LineTo(point, false, false);
                    }
                    else
                    {
                        draw.BeginFigure(point, true, true);
                        started = true;
                    }
                }
            }
        }

        return geometry;
    }

    private void Island(DrawingContext drawing, BitmapSource layer, double way)
    {
        var at = At(way * _now.Slide - layer.PixelWidth / 2d, layer.PixelHeight - Ground);
        drawing.DrawImage(layer, new Rect(at.X, at.Y, layer.PixelWidth * _unit, layer.PixelHeight * _unit));
    }

    private void Tiles(DrawingContext drawing, Size size, BitmapSource tile, double top, double moved)
    {
        var width = tile.PixelWidth * _unit;
        for (var left = Snap(size.Width / 2 - width / 2 - Wrap(moved, tile.PixelWidth) * _unit - width); left < size.Width; left += width)
        {
            if (left + width > 0)
            {
                drawing.DrawImage(tile, new Rect(left, top, width, tile.PixelHeight * _unit));
            }
        }
    }

    /// <summary>One picture of a strip.</summary>
    private void Cell(DrawingContext drawing, BitmapSource strip, int cell, int wide, int tall, Point at, double opacity)
    {
        var place = new Rect(at.X, at.Y, wide * _unit, tall * _unit);
        drawing.PushOpacity(opacity);
        drawing.PushClip(new RectangleGeometry(place));
        drawing.DrawImage(strip, new Rect(at.X - cell * place.Width, at.Y, strip.PixelWidth * _unit, strip.PixelHeight * _unit));
        drawing.Pop();
        drawing.Pop();
    }

    private void Dot(DrawingContext drawing, Brush brush, Point at, int wide, int tall) => drawing.DrawRectangle(brush, null, new Rect(at.X, at.Y, wide * _unit, tall * _unit));

    private static double Wrap(double value, double round) => (value % round + round) % round;

    /// <summary>The same scatter at every start.</summary>
    private static double Chance(int one, int two)
    {
        var value = (uint)(one * 374761393 + two * 668265263);
        value = (value ^ (value >> 13)) * 1274126177;
        return ((value ^ (value >> 16)) & 0xFFFF) / 65536d;
    }

    private static SolidColorBrush Brush(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static BitmapSource Picture(string name) => (BitmapSource)CoreySheet.Picture($"intro-{name}.png");
}
