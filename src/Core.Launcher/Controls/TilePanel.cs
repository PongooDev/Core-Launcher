using System.Windows;
using System.Windows.Controls;

namespace Core.Launcher;

/// <summary>Equal columns that fill the width, as many as fit at <see cref="Narrowest"/>; each row is as high as its highest tile.</summary>
public sealed class TilePanel : Panel
{
    public double Narrowest { get; set; } = 240;

    public double Gap { get; set; } = 14;

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? Narrowest * 3 + Gap * 2 : available.Width;
        var tile = TileWidth(width);
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(tile, double.PositiveInfinity));
        }

        return new Size(width, Rows(width).Sum(row => row.Height + Gap) is var height && height > 0 ? height - Gap : 0);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var tile = TileWidth(final.Width);
        var top = 0d;
        foreach (var (children, height) in Rows(final.Width))
        {
            for (var column = 0; column < children.Length; ++column)
            {
                children[column].Arrange(new Rect(column * (tile + Gap), top, tile, height));
            }

            top += height + Gap;
        }

        return final;
    }

    private int Columns(double width) => Math.Max(1, (int)((width + Gap) / (Narrowest + Gap)));

    private double TileWidth(double width) => Math.Max(0, (width - (Columns(width) - 1) * Gap) / Columns(width));

    private IEnumerable<(UIElement[] Children, double Height)> Rows(double width) =>
        InternalChildren.Cast<UIElement>().Chunk(Columns(width)).Select(row => (row, row.Max(child => child.DesiredSize.Height)));
}
