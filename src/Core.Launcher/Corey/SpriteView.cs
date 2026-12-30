using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>
/// Draws one of the sheet's figures, Corey or his pet, with what he wears. It stands with its feet on <see cref="Foot"/>;
/// moving it costs no layout. Only the body takes the mouse.
/// </summary>
public sealed class SpriteView : FrameworkElement
{
    private const int BodyLeft = 21, BodyTop = 31, BodyWide = 24;

    private static ImageSource? _glow;

    private readonly CoreySheet _sheet = CoreySheet.Shared;
    private readonly WriteableBitmap _bitmap;
    private readonly int[] _pixels;
    private readonly DrawingVisual _glowPart = new();
    private readonly PixelVisual _body = new();
    private readonly TranslateTransform _place = new();
    private (string Anim, int Frame) _shown;
    private double _started;
    private double _due;
    private double _wornSince;
    private bool _mirror;
    private double _scale;

    /// <param name="size">Units for one of his pixels, before it is rounded to the screen's.</param>
    public SpriteView(double size = 3, bool glow = true)
    {
        Size = size;
        _pixels = new int[_sheet.Cell * _sheet.Cell];
        _bitmap = new WriteableBitmap(_sheet.Cell, _sheet.Cell, 96, 96, PixelFormats.Pbgra32, null);
        RenderTransform = _place;
        if (glow)
        {
            _glow ??= CoreySheet.Picture("glow.png");
            AddVisualChild(_glowPart);
        }

        HasGlow = glow;
        AddVisualChild(_body);
        Lay();
    }

    public bool HasGlow { get; }

    /// <summary>How wide he is to the right of his feet, the farther side, and how high, in his own pixels.</summary>
    public const int Reach = 13, Tall = 23;

    /// <summary>How far his cape hangs out to the left of his feet.</summary>
    public const int Behind = 20;

    /// <summary>Units for one drawn pixel at a screen scale: a whole number of the screen's, or his pixels would differ in width.</summary>
    public static double UnitFor(double size, double scale) => Math.Max(1, Math.Round(size * scale)) / scale;

    public double Size { get; private set; }

    /// <summary>One of his pixels in units: always whole pixels of the screen.</summary>
    public double Unit { get; private set; }

    public string Animation => _shown.Anim ?? "";

    public int Frame => _shown.Frame;

    /// <summary>Names of pieces from corey.json.</summary>
    public IReadOnlyList<string> Pieces { get; private set; } = [];

    /// <summary>Where his feet are, in the stage's units.</summary>
    public Point Foot { get; private set; }

    /// <summary>Never for Corey: mirrored he is no C. The pet turns round this way.</summary>
    public bool Mirror
    {
        get => _mirror;
        set
        {
            if (_mirror != value)
            {
                _mirror = value;
                Lay();
            }
        }
    }

    /// <summary>His body's box on the stage.</summary>
    public Rect Body => new(Foot.X + (BodyLeft - _sheet.Center) * Unit, Foot.Y + (BodyTop - _sheet.Ground) * Unit, BodyWide * Unit, (_sheet.Ground - BodyTop) * Unit);

    protected override int VisualChildrenCount => HasGlow ? 2 : 1;

    public void MoveTo(Point foot)
    {
        Foot = foot;
        var dpi = VisualTreeHelper.GetDpi(this);
        if (dpi.DpiScaleX != _scale)
        {
            // The window's first scale comes without OnDpiChanged.
            Lay();
        }

        _place.X = Math.Round(foot.X * dpi.DpiScaleX) / dpi.DpiScaleX;
        _place.Y = Math.Round(foot.Y * dpi.DpiScaleY) / dpi.DpiScaleY;
    }

    public void SetSize(double size)
    {
        Size = size;
        Lay();
    }

    public void Wear(IReadOnlyList<string> pieces, double now)
    {
        Pieces = [.. pieces];
        _wornSince = now;
        Draw(now);
    }

    /// <summary>Starts an animation; one that already runs goes on, unless <paramref name="again"/>.</summary>
    public void Play(string animation, double now, bool again = false)
    {
        if (animation == _shown.Anim && !again)
        {
            return;
        }

        _started = now;
        Show(animation, 0, now);
    }

    /// <summary>The picture for <paramref name="now"/>; returns when the next one is due.</summary>
    public double Update(double now)
    {
        if (_shown.Anim is null || now < _due)
        {
            return _shown.Anim is null ? double.PositiveInfinity : _due;
        }

        var (name, frame) = _shown;
        while (true)
        {
            var anim = _sheet.Anims[name];
            var into = now - _started;
            if (anim.Length <= 0)
            {
                frame = 0;
                break;
            }

            if (!anim.Loop && into >= anim.Length)
            {
                _started += anim.Length;
                name = anim.Next;
                continue;
            }

            frame = CoreySheet.At(anim.Frames, into).Frame;
            break;
        }

        Show(name, frame, now);
        return _due;
    }

    protected override Visual GetVisualChild(int index) => HasGlow && index == 0 ? _glowPart : _body;

    protected override Size MeasureOverride(Size availableSize) => default;

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Lay();
        MoveTo(Foot);
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters at)
    {
        var body = Body;
        body.Offset(-Foot.X, -Foot.Y);
        return body.Contains(at.HitPoint) ? new PointHitTestResult(this, at.HitPoint) : null;
    }

    private void Show(string animation, int frame, double now)
    {
        _shown = (animation, frame);
        Draw(now);
    }

    private void Draw(double now)
    {
        if (_shown.Anim is null)
        {
            return;
        }

        var anim = _sheet.Anims[_shown.Anim];
        _sheet.Compose(_pixels, _shown.Anim, _shown.Frame, Pieces, now - _wornSince);
        _bitmap.WritePixels(new Int32Rect(0, 0, _sheet.Cell, _sheet.Cell), _pixels, _sheet.Cell * 4, 0);
        _due = double.PositiveInfinity;
        if (anim.Length > 0 && (anim.Frames.Length > 1 || !anim.Loop))
        {
            var into = now - _started;
            var round = anim.Loop ? Math.Floor(into / anim.Length) * anim.Length : 0;
            _due = _started + round + anim.Frames.Take(_shown.Frame + 1).Sum(frame => (double)frame.Ms);
        }

        foreach (var piece in _sheet.Worn(anim, Pieces))
        {
            _due = Math.Min(_due, _wornSince + CoreySheet.At(piece.Frames, now - _wornSince).Due);
        }
    }

    private void Lay()
    {
        _scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Unit = UnitFor(Size, _scale);
        var cell = _sheet.Cell * Unit;
        using (var drawing = _body.RenderOpen())
        {
            if (_mirror)
            {
                drawing.PushTransform(new ScaleTransform(-1, 1));
            }

            drawing.DrawImage(_bitmap, new Rect(-_sheet.Center * Unit, -_sheet.Ground * Unit, cell, cell));
        }

        if (HasGlow)
        {
            var size = _sheet.GlowSize * Unit;
            using var drawing = _glowPart.RenderOpen();
            drawing.DrawImage(_glow, new Rect((_sheet.GlowCenter[0] - _sheet.Center) * Unit - size / 2, (_sheet.GlowCenter[1] - _sheet.Ground) * Unit - size / 2, size, size));
        }
    }
}
