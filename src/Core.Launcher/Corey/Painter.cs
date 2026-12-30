using System.Windows;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>An element that is only a drawing. Pixel art stays sharp.</summary>
internal sealed class Painter : FrameworkElement
{
    private readonly Action<DrawingContext, Size> _paint;

    public Painter(Action<DrawingContext, Size> paint)
    {
        _paint = paint;
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    protected override void OnRender(DrawingContext drawing) => _paint(drawing, new Size(ActualWidth, ActualHeight));
}
