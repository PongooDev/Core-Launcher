using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>Pixel art in a page. At every scale each of its pixels is a whole number of the screen's, about <see cref="Unit"/> wide.</summary>
public sealed class PixelImage : FrameworkElement
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(nameof(Source), typeof(BitmapSource), typeof(PixelImage),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public PixelImage()
    {
        IsHitTestVisible = false;
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    public BitmapSource? Source
    {
        get => (BitmapSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public double Unit { get; init; } = 2;

    protected override Size MeasureOverride(Size availableSize) => Whole();

    protected override void OnRender(DrawingContext drawing)
    {
        if (Source is { } picture)
        {
            drawing.DrawImage(picture, new Rect(Whole()));
        }
    }

    private Size Whole()
    {
        var unit = SpriteView.UnitFor(Unit, VisualTreeHelper.GetDpi(this).DpiScaleX);
        return Source is { } picture ? new Size(picture.PixelWidth * unit, picture.PixelHeight * unit) : default;
    }
}
