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

    /// <summary>A control he may stand on when a page has no place for him is at least this wide.</summary>
    private const double WideControl = 110;

    /// <summary>The menu's width: the floor starts beside it.</summary>
    private const double Menu = 184;

    /// <returns>Taken: what he may not stand in front of. Flown: the same and every <c>Spot.Whole</c>, for what comes through the air.</returns>
    public static (List<Ledge> Ledges, List<Rect> Taken, List<Rect> Flown) Look(Visual root, FrameworkElement stage, double unit)
    {
        var spots = new List<FrameworkElement>();
        var taken = new List<Rect>();
        var whole = new List<Rect>();
        var controls = new List<FrameworkElement>();
        Walk(root, stage, new Rect(0, 0, stage.ActualWidth, stage.ActualHeight), spots, taken, whole, controls);
        var ledges = new List<Ledge>();
        foreach (var spot in spots)
        {
            if (Edge(spot, stage) is { } edge)
            {
                ledges.AddRange(Free(edge, taken, unit));
            }
        }

        if (ledges.Count == 0)
        {
            // No marked place is free: on top of a wide field or button, where it takes no click from it.
            foreach (var control in controls.Where(control => control.ActualWidth >= WideControl))
            {
                if (Edge(control, stage) is { } edge && edge.Left > Menu)
                {
                    ledges.AddRange(Free(edge, taken, unit));
                }
            }
        }

        if (stage.ActualHeight > 0)
        {
            ledges.AddRange(Free(new Ledge(Floor, stage.ActualHeight, Menu + 8, stage.ActualWidth - 8), taken, unit));
        }

        return (ledges, taken, [.. taken, .. whole]);
    }

    /// <summary>The marked part of an element's top edge now, or null when it is scrolled away, off the stage or an empty list, which has no edge to see.</summary>
    public static Ledge? Edge(FrameworkElement spot, FrameworkElement stage)
    {
        if (spot.ActualWidth <= 0 || spot is ScrollViewer { ExtentHeight: < 1 } || Box(spot, stage) is not { } box)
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
        return box.Top < 70 || box.Top > stage.ActualHeight
            ? null
            : new Ledge(Spot.GetName(spot) ?? "control", box.Top, box.Left + box.Width * room.X, box.Left + box.Width * room.Y, spot);
    }

    /// <summary>What is left of an edge for his feet when nothing in <paramref name="taken"/> may be covered.</summary>
    public static List<Ledge> Free(Ledge edge, IReadOnlyList<Rect> taken, double unit)
    {
        double half = SpriteView.Reach * unit, cape = SpriteView.Behind * unit, up = SpriteView.Tall * unit + 2;
        var free = new List<(double Left, double Right)> { (edge.Left + half, edge.Right - half) };
        foreach (var box in taken.Where(box => box.Bottom > edge.Y - up && box.Top < edge.Y - 1))
        {
            var (from, to) = (box.Left - half, box.Right + cape);
            free = [.. free.SelectMany(part => new[] { (part.Left, Math.Min(part.Right, from)), (Math.Max(part.Left, to), part.Right) }.Where(rest => rest.Item2 >= rest.Item1)).Distinct()];
        }

        return [.. free.Where(part => part.Right >= part.Left).Select(part => edge with { Left = part.Left, Right = part.Right })];
    }

    /// <summary>Where on a ledge he can sit: his legs, ten of his pixels, hang over nothing that matters.</summary>
    public static List<Ledge> Seats(Ledge ledge, IReadOnlyList<Rect> taken, double unit)
    {
        if (ledge.Name is Floor or "control")
        {
            return [];
        }

        // The same as standing on an edge that much lower, with room for the legs only.
        double half = 7 * unit, legs = 10 * unit;
        var under = taken.Where(box => box.Top < ledge.Y + legs && box.Bottom > ledge.Y + 1).ToArray();
        var free = new List<(double Left, double Right)> { (ledge.Left, ledge.Right) };
        foreach (var box in under)
        {
            free = [.. free.SelectMany(part => new[] { (part.Left, Math.Min(part.Right, box.Left - half)), (Math.Max(part.Left, box.Right + half), part.Right) }.Where(rest => rest.Item2 >= rest.Item1)).Distinct()];
        }

        return [.. free.Select(part => ledge with { Left = part.Left, Right = part.Right })];
    }

    /// <summary>The edge to fall on when let go at <paramref name="from"/>: the first one below, else the nearest.</summary>
    public static Ledge? Nearest(IReadOnlyList<Ledge> ledges, Point from) =>
        ledges.OrderBy(ledge =>
        {
            var aside = Math.Abs(ledge.Clamp(from.X) - from.X);
            var down = ledge.Y - from.Y;
            return aside * 1.5 + (down >= -10 ? down : -down * 3);
        }).FirstOrDefault();

    private static void Walk(DependencyObject parent, FrameworkElement stage, Rect seen, List<FrameworkElement> spots, List<Rect> taken, List<Rect> flown, List<FrameworkElement> controls)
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

                if (Spot.GetWhole(element) && Box(element, stage) is { } all)
                {
                    flown.Add(all);
                }

                // A card he may use the edge of: what is written on it counts, not the whole of it.
                if (Matters(element) && !(element is ButtonBase && Spot.GetName(element) is { Length: > 0 }))
                {
                    if (Box(element, stage) is { } whole && Rect.Intersect(whole, seen) is { Width: > 1, Height: > 1 } box)
                    {
                        taken.Add(box);
                        if (element is ButtonBase or TextBoxBase)
                        {
                            controls.Add(element);
                        }
                    }

                    continue;
                }
            }

            // What a list has scrolled out of sight is in nobody's way.
            var part = child is ScrollViewer scroller && Box(scroller, stage) is { } view ? Rect.Intersect(seen, view) : seen;
            if (!part.IsEmpty)
            {
                Walk(child, stage, part, spots, taken, flown, controls);
            }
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
