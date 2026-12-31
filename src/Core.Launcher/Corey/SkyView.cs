using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>
/// The clouds his bus flies past while a game loads: the nearer, the faster and the clearer. Each stays whole inside
/// <see cref="Area"/>, where nothing of the page is, and fades at its ends. Drawn once; moving them costs no drawing.
/// </summary>
internal sealed class SkyView : FrameworkElement
{
    /// <param name="Up">Its upper edge above the area's lower one, in Corey's pixels.</param>
    /// <param name="Speed">Pixels a step.</param>
    /// <param name="Start">Where on its way it begins, 0 to 1.</param>
    private sealed record Drift(string Picture, int Up, double Speed, double Start, double Clear);

    private static readonly Drift[] Behind =
    [
        new("sky_small", 50, 0.5, 0.2, 0.35), new("sky_small", 27, 0.5, 0.75, 0.35), new("sky_bird", 46, 0.75, 0.05, 0.6),
        new("sky_middle", 39, 1, 0.55, 0.55), new("sky_big", 19, 1.5, 0.12, 0.75),
    ];

    /// <summary>Low enough to pass before the wheels, never before him.</summary>
    private static readonly Drift[] Before = [new("sky_middle", 6, 2, 0.3, 0.95)];

    private const int FadesOver = 6;

    private readonly Drift[] _drifts;
    private readonly PixelVisual[] _clouds;
    private readonly (int Wide, int High)[] _sizes;
    private double _unit;

    public SkyView(bool before)
    {
        _drifts = before ? Before : Behind;
        _clouds = [.. _drifts.Select(_ => new PixelVisual())];
        _sizes = new (int, int)[_drifts.Length];
        IsHitTestVisible = false;
        Visibility = Visibility.Hidden;
        foreach (var cloud in _clouds)
        {
            AddVisualChild(cloud);
        }
    }

    public Rect Area { get; private set; }

    protected override int VisualChildrenCount => _clouds.Length;

    protected override Visual GetVisualChild(int index) => _clouds[index];

    protected override Size MeasureOverride(Size availableSize) => default;

    public void Over(Rect area, double unit)
    {
        Area = area;
        if (unit == _unit)
        {
            return;
        }

        _unit = unit;
        var sheet = CoreySheet.Shared;
        var pixels = new int[sheet.Cell * sheet.Cell];
        for (var index = 0; index < _clouds.Length; ++index)
        {
            sheet.Compose(pixels, _drifts[index].Picture, 0, [], 0);
            var used = Enumerable.Range(0, pixels.Length).Where(at => pixels[at] != 0).ToArray();
            var (wide, high) = _sizes[index] = (used.Max(at => at % sheet.Cell) + 1, used.Max(at => at / sheet.Cell) + 1);
            var picture = BitmapSource.Create(wide, high, 96, 96, PixelFormats.Pbgra32, null, pixels, sheet.Cell * 4);
            picture.Freeze();
            using var drawing = _clouds[index].RenderOpen();
            drawing.DrawImage(picture, new Rect(0, 0, wide * unit, high * unit));
        }
    }

    /// <param name="steps">How far the bus has flown.</param>
    /// <param name="strength">0 to 1: they come with the lift-off and go with the bus.</param>
    public void Show(double steps, double strength, bool left)
    {
        Visibility = strength > 0 ? Visibility.Visible : Visibility.Hidden;
        if (strength <= 0)
        {
            return;
        }

        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        for (var index = 0; index < _clouds.Length; ++index)
        {
            var (drift, room) = (_drifts[index], Math.Floor(Area.Width / _unit) - _sizes[index].Wide);
            if (room < FadesOver * 2 || drift.Up * _unit > Area.Height + 0.5)
            {
                _clouds[index].Opacity = 0;
                continue;
            }

            var gone = Math.Floor((drift.Start * room + drift.Speed * steps) % room);
            // Whole pixels of the screen, or they blur.
            var at = new Point(Area.Left + (left ? gone : room - gone) * _unit, Area.Bottom - drift.Up * _unit);
            _clouds[index].Offset = new Vector(Math.Round(at.X * scale) / scale, Math.Round(at.Y * scale) / scale);
            _clouds[index].Opacity = drift.Clear * strength * Math.Min(1, Math.Min(gone, room - gone) / FadesOver);
        }
    }
}
