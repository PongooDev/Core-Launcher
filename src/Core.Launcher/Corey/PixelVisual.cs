using System.Windows.Media;

namespace Core.Launcher;

/// <summary>A drawing whose pictures keep hard pixels. RenderOptions only reaches elements; a plain DrawingVisual ignores it and blends.</summary>
internal sealed class PixelVisual : DrawingVisual
{
    public PixelVisual() => VisualBitmapScalingMode = BitmapScalingMode.NearestNeighbor;
}
