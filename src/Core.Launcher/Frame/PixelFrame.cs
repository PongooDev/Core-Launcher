using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>
/// Corey's outline around a control: stepped corners, a blue ring, a black ring, then the fill with a light row on top
/// and a dark one below. Only for the one main button of a page and for what belongs to him.
/// </summary>
public sealed class PixelFrame : Decorator
{
    public static readonly DependencyProperty FillProperty = Register(nameof(Fill), Brushes.Transparent);
    public static readonly DependencyProperty RingProperty = Register(nameof(Ring), new SolidColorBrush(Color.FromRgb(0, 174, 239)));
    public static readonly DependencyProperty InkProperty = Register(nameof(Ink), new SolidColorBrush(Color.FromRgb(8, 12, 16)));
    public static readonly DependencyProperty CellProperty = DependencyProperty.Register(nameof(Cell), typeof(double), typeof(PixelFrame),
        new FrameworkPropertyMetadata(3d, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    private static readonly Brush Shine = Frozen(Color.FromArgb(70, 255, 255, 255));
    private static readonly Brush Shade = Frozen(Color.FromArgb(70, 0, 0, 0));

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush Ring
    {
        get => (Brush)GetValue(RingProperty);
        set => SetValue(RingProperty, value);
    }

    public Brush Ink
    {
        get => (Brush)GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    /// <summary>One pixel of the outline, in units.</summary>
    public double Cell
    {
        get => (double)GetValue(CellProperty);
        set => SetValue(CellProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var edge = Cell * 4;
        Child?.Measure(new Size(Math.Max(0, constraint.Width - edge), Math.Max(0, constraint.Height - edge)));
        return new Size((Child?.DesiredSize.Width ?? 0) + edge, (Child?.DesiredSize.Height ?? 0) + edge);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var edge = Cell * 2;
        Child?.Arrange(new Rect(edge, edge, Math.Max(0, size.Width - edge * 2), Math.Max(0, size.Height - edge * 2)));
        return size;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var cell = Cell;
        if (ActualWidth < cell * 10 || ActualHeight < cell * 8)
        {
            return;
        }

        drawing.DrawGeometry(Ring, null, Stepped(0));
        drawing.DrawGeometry(Ink, null, Stepped(cell));
        drawing.DrawGeometry(Fill, null, Stepped(cell * 2));
        drawing.DrawRectangle(Shine, null, new Rect(cell * 4, cell * 2, ActualWidth - cell * 8, cell));
        drawing.DrawRectangle(Shade, null, new Rect(cell * 4, ActualHeight - cell * 3, ActualWidth - cell * 8, cell));
    }

    /// <summary>The rectangle <paramref name="inset"/> units in, with two steps off each corner.</summary>
    private StreamGeometry Stepped(double inset)
    {
        double left = inset, top = inset, right = ActualWidth - inset, bottom = ActualHeight - inset, c = Cell;
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(new Point(left + 2 * c, top), true, true);
            path.PolyLineTo(
            [
                new(right - 2 * c, top), new(right - 2 * c, top + c), new(right - c, top + c), new(right - c, top + 2 * c), new(right, top + 2 * c),
                new(right, bottom - 2 * c), new(right - c, bottom - 2 * c), new(right - c, bottom - c), new(right - 2 * c, bottom - c), new(right - 2 * c, bottom),
                new(left + 2 * c, bottom), new(left + 2 * c, bottom - c), new(left + c, bottom - c), new(left + c, bottom - 2 * c), new(left, bottom - 2 * c),
                new(left, top + 2 * c), new(left + c, top + 2 * c), new(left + c, top + c), new(left + 2 * c, top + c),
            ], false, false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static DependencyProperty Register(string name, Brush value)
    {
        value.Freeze();
        return DependencyProperty.Register(name, typeof(Brush), typeof(PixelFrame), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
