using System.Windows;

namespace Core.Launcher;

/// <summary>
/// Something he does now and then that needs more room than he does. The room is in his own pixels: from his feet to the
/// left, right and up, and for the fishing line a strip below the edge.
/// </summary>
public sealed record Pastime(string Name, int Left, int Right, int Up, (int Left, int Right, int Down)? Below = null);

/// <summary>When he does one, which, and where on his edge. No screen in here.</summary>
public sealed class Pastimes(Random random)
{
    /// <summary>Between two of them, in milliseconds.</summary>
    public const double AtLeast = 60_000, AtMost = 130_000;

    /// <summary>How near the mouse comes before he jumps out of the bush.</summary>
    public const double Startles = 170;

    /// <summary>Over the edge; where something is below it, in a <see cref="Pond"/> of his own.</summary>
    public static readonly Pastime Fish = new("fish", 24, 13, 39, (-24, -10, 11)), Ramp = new("ramp", 30, 13, 41), Chest = new("chest", 13, 28, 31), Bush = new("bush_in", 23, 25, 32), Peek = new("peek", 0, 0, 0),
        Campfire = new("campfire", 13, 25, 23),
        Pond = new("pond", 24, 13, 39);

    public static readonly IReadOnlyList<Pastime> All = [Fish, Ramp, Chest, Bush, Peek];

    private double _next = double.NaN;
    private string _last = "";

    /// <summary>Whether it is time for one.</summary>
    public bool IsDue(double now)
    {
        if (double.IsNaN(_next))
        {
            // Nothing in the first minute: he has only just arrived.
            _next = now + Pause();
        }

        return now >= _next;
    }

    /// <summary>The one to do now, of those there is room for; null when it isn't time yet.</summary>
    public Pastime? Next(double now, IReadOnlyList<Pastime> possible)
    {
        var due = IsDue(now);
        var choices = possible.Where(pastime => pastime.Name != _last).ToArray();
        if (!due || choices.Length == 0)
        {
            return null;
        }

        var pastime = choices[random.Next(choices.Length)];
        (_last, _next) = (pastime.Name, now + Pause());
        return pastime;
    }

    private double Pause() => AtLeast + random.NextDouble() * (AtMost - AtLeast);

    /// <summary>What is on the hook: mostly a fish, sometimes a boot, rarely a tiny llama.</summary>
    public string Catch(bool overEdge) => (overEdge ? "fish" : "pond") + random.Next(10) switch { < 6 => "", < 9 => "_boot", _ => "_llama" };

    /// <summary>The nearest place on his edge with room for it, over nothing that matters; null when there is none.</summary>
    public static double? Place(Pastime pastime, Ledge ledge, double x, double unit, IReadOnlyList<Rect> taken)
    {
        // The edge itself goes on for his own width beyond where his feet may be.
        var spare = 13 * unit;
        double from = ledge.Left - spare + pastime.Left * unit, to = ledge.Right + spare - pastime.Right * unit;
        (from, to) = (Math.Max(from, ledge.Left), Math.Min(to, ledge.Right));
        if (to < from)
        {
            return null;
        }

        var near = Math.Clamp(x, from, to);
        for (var aside = 0d; near - aside >= from || near + aside <= to; aside += 12)
        {
            foreach (var at in new[] { near - aside, near + aside })
            {
                if (at >= from && at <= to && IsFree(at))
                {
                    return at;
                }
            }
        }

        return null;

        bool IsFree(double at)
        {
            var above = new Rect(at - pastime.Left * unit, ledge.Y - pastime.Up * unit, (pastime.Left + pastime.Right) * unit, pastime.Up * unit - 1);
            if (taken.Any(above.IntersectsWith))
            {
                return false;
            }

            return pastime.Below is not { } strip || !taken.Any(new Rect(at + strip.Left * unit, ledge.Y + 1, (strip.Right - strip.Left) * unit, strip.Down * unit).IntersectsWith);
        }
    }

    /// <summary>Where he can look in from behind the window's side with nothing under him, there or on his way from <paramref name="foot"/>.</summary>
    public static (Point Out, Point In)? Side(Size stage, Point foot, double unit, IReadOnlyList<Rect> taken, Random random)
    {
        var sides = new List<(Point Out, Point In)>();
        foreach (var right in new[] { true, false })
        {
            // So much of him that both eyes and the C's opening are to be seen.
            var x = right ? stage.Width - 5 * unit : 4 * unit;
            var y = Enumerable.Range(0, 60).Select(step => 130 + step * 12d).Where(y => y < stage.Height - 40).OrderBy(y => Math.Abs(y - foot.Y + 120))
                .Cast<double?>().FirstOrDefault(y => !taken.Any(new Rect(x - 13 * unit, y!.Value - 26 * unit, 28 * unit, 28 * unit).IntersectsWith));
            // His jump goes a little higher than the straight line.
            if (y is { } free && Flights.IsFree(new Way(foot, new Point(x, free)), 13 * unit, 24 * unit + 60, taken))
            {
                sides.Add((new(right ? stage.Width + 16 * unit : -16 * unit, free), new(x, free)));
            }
        }

        return sides.Count == 0 ? null : sides[random.Next(sides.Count)];
    }
}
