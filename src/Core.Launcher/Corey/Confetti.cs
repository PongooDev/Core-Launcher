using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>The party's paper. Bursts out, tumbles down, gone: draws only while some of it is in the air, and never takes a click.</summary>
public sealed class Confetti : FrameworkElement, IActor
{
    private const double Gravity = 520, Drag = 1.5, TopSpeed = 190, Step = 33, Most = 220;

    private static ImageSource[][]? _pictures;

    private readonly Random _random;
    private readonly List<Paper> _papers = [];
    private double _last;

    public Confetti(Random random)
    {
        _random = random;
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    public int Count => _papers.Count;

    /// <summary>Throws some up from a place on the stage.</summary>
    public void Burst(Point from, int count, double now)
    {
        if (_papers.Count == 0)
        {
            _last = now;
        }

        for (var index = 0; index < count && _papers.Count < Most; ++index)
        {
            var angle = -Math.PI / 2 + (_random.NextDouble() - 0.5) * 1.9;
            var speed = 260 + _random.NextDouble() * 420;
            _papers.Add(new Paper(from, new Vector(Math.Cos(angle) * speed, Math.Sin(angle) * speed), _random.Next(8), _random.NextDouble() * 400, _random.NextDouble() * Math.PI * 2));
        }

        InvalidateVisual();
    }

    public void Clear()
    {
        _papers.Clear();
        InvalidateVisual();
    }

    public double Update(double now)
    {
        if (_papers.Count == 0)
        {
            return double.PositiveInfinity;
        }

        if (now - _last >= Step - 5)
        {
            var seconds = Math.Min(0.1, (now - _last) / 1000);
            _last = now;
            foreach (var paper in _papers)
            {
                var speed = paper.Speed;
                speed.X -= speed.X * Drag * seconds;
                speed.Y = Math.Min(TopSpeed, speed.Y + Gravity * seconds);
                paper.Speed = speed;
                paper.At += new Vector(speed.X + Math.Sin(now / 260 + paper.Sway) * 26, speed.Y) * seconds;
            }

            _papers.RemoveAll(paper => paper.At.Y > ActualHeight + 20);
            InvalidateVisual();
        }

        return _papers.Count == 0 ? double.PositiveInfinity : _last + Step;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (_papers.Count == 0)
        {
            return;
        }

        _pictures ??= Cut();
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var size = SpriteView.UnitFor(2, scale) * 8;
        foreach (var paper in _papers)
        {
            var frames = _pictures[paper.Kind];
            var picture = frames[(int)((_last + paper.Turn) / 90) % frames.Length];
            drawing.DrawImage(picture, new Rect(Math.Round(paper.At.X * scale) / scale, Math.Round(paper.At.Y * scale) / scale, size, size));
        }
    }

    private static ImageSource[][] Cut()
    {
        var sheet = CoreySheet.Shared;
        return [.. Enumerable.Range(0, 8).Select(kind => sheet.Anims[$"confetti_{kind}"].Frames.Select((_, frame) =>
        {
            var pixels = new int[sheet.Cell * sheet.Cell];
            sheet.Compose(pixels, $"confetti_{kind}", frame, [], 0);
            var whole = BitmapSource.Create(sheet.Cell, sheet.Cell, 96, 96, PixelFormats.Pbgra32, null, pixels, sheet.Cell * 4);
            var part = new CroppedBitmap(whole, new Int32Rect(28, 28, 8, 8));
            part.Freeze();
            return (ImageSource)part;
        }).ToArray())];
    }

    private sealed class Paper(Point at, Vector speed, int kind, double turn, double sway)
    {
        public Point At { get; set; } = at;

        public Vector Speed { get; set; } = speed;

        public int Kind { get; } = kind;

        public double Turn { get; } = turn;

        public double Sway { get; } = sway;
    }
}
