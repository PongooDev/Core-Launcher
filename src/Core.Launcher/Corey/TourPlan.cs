using System.Windows;

namespace Core.Launcher;

/// <param name="Stand">The <c>Spot.Tour</c> he walks to.</param>
/// <param name="Show">The parts that stay bright; the rest is dimmed.</param>
public sealed record TourStop(string Stand, IReadOnlyList<string> Show, string Text);

/// <summary>Where he stands and where the card with his words goes; both in the window's units.</summary>
public readonly record struct TourPlace(Point Feet, Point Card);

/// <summary>The tour's five stops, all on Home, and where things go there. No controls in here.</summary>
public static class TourPlan
{
    /// <summary>His size in the tour: 3 units a pixel.</summary>
    public const int Scale = 3;

    /// <summary>Room he needs above his feet, hat included.</summary>
    public const double Headroom = 110;

    public static IReadOnlyList<TourStop> Stops { get; } =
    [
        new("build", ["build"], "Pick the Fortnite build you want to play here."),
        new("play", ["backend", "play"], "Then press Play. \"Play on\" is where: your own backend or a friend's."),
        new("servers", ["servers", "status"], "Servers is for hosting matches. The box on Home shows what is running."),
        new("admin", ["admin"], "The admin panel has the bots, events, item shop and more."),
        new("corey", ["corey", "music"], "Stuck? Ask me here. Click me for a party, and play every day for new outfits. The note turns the music off, Settings turns me off."),
    ];

    /// <summary>
    /// Beside a menu entry the card goes to its right and he stands on the card. Anywhere else he stands on the thing
    /// itself, with the card next to him.
    /// </summary>
    public static TourPlace Place(Rect target, Size card, Size window)
    {
        const double edge = 12;
        if (target.Right < window.Width * 0.3 && target.Left < 40)
        {
            var top = Hold(target.Top + target.Height / 2 - card.Height / 2, Headroom, window.Height - card.Height - edge);
            return new(new Point(target.Right + 16 + 52, top), new Point(target.Right + 16, top));
        }

        var feet = new Point(Hold(target.Left + Math.Min(60, target.Width / 2), 60, window.Width - 60), Math.Max(target.Top, Headroom));
        var right = feet.X + 48;
        var left = right + card.Width <= window.Width - edge ? right : feet.X - 48 - card.Width;
        return new(feet, new Point(Hold(left, edge, window.Width - card.Width - edge), Hold(feet.Y - card.Height - 18, edge, window.Height - card.Height - edge)));
    }

    /// <summary>How long the way takes: never slow, never a flash.</summary>
    public static double Walk(Point from, Point to) => Math.Clamp((to - from).Length / 0.55, 380, 1000);

    /// <summary>Where he is on the way. Along one edge to the right he runs, everywhere else he jumps in an arc.</summary>
    public static (Point Feet, string Anim) On(Point from, Point to, double part)
    {
        var at = from + (to - from) * part;
        if (Math.Abs(to.Y - from.Y) < 2 && to.X >= from.X)
        {
            return (at, "run");
        }

        var height = Math.Min(130, 40 + (to - from).Length * 0.2);
        return (new Point(at.X, at.Y - height * 4 * part * (1 - part)), part < 0.55 ? "jump" : "fall");
    }

    private static double Hold(double value, double low, double high) => Math.Max(low, Math.Min(value, high));
}
