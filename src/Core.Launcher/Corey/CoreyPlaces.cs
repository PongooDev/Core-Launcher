using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>A free piece of an edge: his feet may be anywhere from <see cref="Left"/> to <see cref="Right"/>.</summary>
public sealed record Ledge(string Name, double Y, double Left, double Right, FrameworkElement? Element = null)
{
    public double Width => Right - Left;

    public double Clamp(double x) => Math.Clamp(x, Left, Right);
}

/// <summary>
/// Where Corey can be on what is showing: the <see cref="Spot"/>s and the window's lower edge, minus every part with a
/// control or text on it. So a page that puts something new there loses the place, not the control.
/// </summary>
public static class CoreyPlaces
{
    public const string Floor = "floor";

    /// <summary>What he needs to each side of his middle, and above the edge.</summary>
    public const double Half = 38, Up = 74;

    /// <summary>How far his legs hang down when he sits.</summary>
    public const double Legs = 30;

    /// <summary>The menu's width: the floor starts beside it.</summary>
    private const double Menu = 184;

    public static (List<Ledge> Ledges, List<Rect> Taken) Look(Visual root, FrameworkElement stage)
    {
        var spots = new List<FrameworkElement>();
        var taken = new List<Rect>();
        Walk(root, stage, spots, taken);
        var ledges = new List<Ledge>();
        foreach (var spot in spots)
        {
            if (Edge(spot, stage) is { } edge)
            {
                ledges.AddRange(Free(edge, taken));
            }
        }

        if (stage.ActualHeight > 0)
        {
            ledges.AddRange(Free(new Ledge(Floor, stage.ActualHeight, Menu + 8, stage.ActualWidth - 8), taken));
        }

        return (ledges, taken);
    }

    /// <summary>The marked part of an element's top edge now, or null when it is scrolled away or off the stage.</summary>
    public static Ledge? Edge(FrameworkElement spot, FrameworkElement stage)
    {
        if (spot.ActualWidth <= 0 || Box(spot, stage) is not { } box)
        {
            return null;
        }

        for (DependencyObject? above = VisualTreeHelper.GetParent(spot); above is not null; above = VisualTreeHelper.GetParent(above))
        {
            if (above is UIElement { Visibility: not Visibility.Visible })
            {
                return null;
            }

            if (above is ScrollViewer scroller && Box(scroller, stage) is { } view && (box.Top < view.Top + 4 || box.Top > view.Bottom + 1))
            {
                return null;
            }
        }

        var room = Spot.GetRoom(spot);
        return box.Top < Up || box.Top > stage.ActualHeight
            ? null
            : new Ledge(Spot.GetName(spot)!, box.Top, box.Left + box.Width * room.X, box.Left + box.Width * room.Y, spot);
    }

    /// <summary>What is left of an edge for his feet when nothing in <paramref name="taken"/> may be covered.</summary>
    public static List<Ledge> Free(Ledge edge, IReadOnlyList<Rect> taken)
    {
        var free = new List<(double Left, double Right)> { (edge.Left + Half, edge.Right - Half) };
        foreach (var box in taken.Where(box => box.Bottom > edge.Y - Up && box.Top < edge.Y - 1))
        {
            var (from, to) = (box.Left - Half, box.Right + Half);
            free = [.. free.SelectMany(part => new[] { (part.Left, Math.Min(part.Right, from)), (Math.Max(part.Left, to), part.Right) }.Where(rest => rest.Item2 >= rest.Item1)).Distinct()];
        }

        return [.. free.Where(part => part.Right >= part.Left).Select(part => edge with { Left = part.Left, Right = part.Right })];
    }

    /// <summary>His legs would hang over nothing that matters.</summary>
    public static bool CanSit(Ledge ledge, double x, IReadOnlyList<Rect> taken) =>
        ledge.Name != Floor && !taken.Any(box => box.IntersectsWith(new Rect(x - 24, ledge.Y + 1, 48, Legs)));

    /// <summary>The edge to fall on when let go at <paramref name="from"/>: the first one below, else the nearest.</summary>
    public static Ledge? Nearest(IReadOnlyList<Ledge> ledges, Point from) =>
        ledges.OrderBy(ledge =>
        {
            var aside = Math.Abs(ledge.Clamp(from.X) - from.X);
            var down = ledge.Y - from.Y;
            return aside * 1.5 + (down >= -10 ? down : -down * 3);
        }).FirstOrDefault();

    private static void Walk(DependencyObject parent, FrameworkElement stage, List<FrameworkElement> spots, List<Rect> taken)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); ++index)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child == stage || child is UIElement { Visibility: not Visibility.Visible })
            {
                continue;
            }

            if (child is FrameworkElement element)
            {
                if (Spot.GetName(element) is { Length: > 0 })
                {
                    spots.Add(element);
                }

                if (Matters(element))
                {
                    if (Box(element, stage) is { Width: > 1, Height: > 1 } box)
                    {
                        taken.Add(box);
                    }

                    continue;
                }
            }

            Walk(child, stage, spots, taken);
        }
    }

    private static bool Matters(FrameworkElement element) => element switch
    {
        TextBlock text => text.Text.Length > 0 || text.Inlines.Count > 0,
        ScrollBar bar => bar.IsEnabled && bar.Maximum > bar.Minimum,
        ButtonBase or TextBoxBase or PasswordBox or Slider or ComboBox or ListBoxItem or PixelIcon => true,
        // Not the background.
        Image picture => picture.ActualWidth < 300,
        _ => false,
    };

    private static Rect? Box(FrameworkElement element, FrameworkElement stage)
    {
        try
        {
            var size = new Size(element.ActualWidth, element.ActualHeight);
            if (element is TextBlock { TextAlignment: TextAlignment.Left } text)
            {
                // A stretched line of text is as wide as its place, not as its words.
                size.Width = Math.Min(size.Width, Math.Max(0, text.DesiredSize.Width - text.Margin.Left - text.Margin.Right));
            }

            return element.TransformToVisual(stage).TransformBounds(new Rect(size));
        }
        catch (InvalidOperationException)
        {
            // Not in the same tree any more.
            return null;
        }
    }
}
