using System.Windows;
using System.Windows.Controls;

namespace Core.Launcher;

/// <summary>Rows under each other, the newest last. When there isn't room for all, the oldest are left out whole.</summary>
public sealed class TailPanel : Panel
{
    /// <summary>Out of sight, and out of the way of everything that looks for free places.</summary>
    private const double Away = -10_000;

    public TailPanel() => ClipToBounds = true;

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(available.Width, double.PositiveInfinity));
        }

        var shown = InternalChildren.Cast<UIElement>().Skip(First(available.Height)).ToArray();
        return new Size(shown.Select(child => child.DesiredSize.Width).DefaultIfEmpty().Max(), shown.Sum(child => child.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (first, top) = (First(final.Height), 0d);
        for (var index = 0; index < InternalChildren.Count; ++index)
        {
            var (child, height) = (InternalChildren[index], InternalChildren[index].DesiredSize.Height);
            child.Arrange(new Rect(0, index < first ? Away : top, final.Width, height));
            top += index < first ? 0 : height;
        }

        return final;
    }

    /// <summary>The oldest row that still fits with all after it.</summary>
    private int First(double room)
    {
        var first = InternalChildren.Count;
        while (first > 0 && (room -= InternalChildren[first - 1].DesiredSize.Height) >= -0.5)
        {
            --first;
        }

        return first;
    }
}
