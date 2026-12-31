using System.Windows;

namespace Core.Launcher;

/// <summary>A way through the air from one place to another.</summary>
/// <param name="Bow">0 = straight; more hangs through that much in its middle.</param>
public readonly record struct Way(Point From, Point To, double Bow = 0)
{
    /// <summary>Comes down steeply and levels out before the ground.</summary>
    public static Way Landing(Point from, Point to) => new(from, to, Math.Abs(to.Y - from.Y) / 4);

    /// <summary>Leaves level and climbs more and more.</summary>
    public static Way Climbing(Point from, Point to) => Landing(from, to);

    public Point At(double part)
    {
        var at = From + (To - From) * part;
        return at with { Y = at.Y + 4 * Bow * part * (1 - part) };
    }
}

/// <summary>Which ways through the window pass over nothing that matters.</summary>
public static class Flights
{
    /// <summary>The bus' box around its foot, in its own pixels, and his place on its open back.</summary>
    public const int BusHalf = 26, BusTall = 54, SeatAside = 12, SeatUp = 8;

    /// <summary>How high it hangs in the air, the best first.</summary>
    private static readonly int[] Lifts = [16, 10, 5, 0];

    private const int SkyAside = 62;

    /// <summary>The same for him under the glider.</summary>
    public const int GliderHalf = 25, GliderTall = 53;

    /// <summary>Whether a box of this size, standing on its foot, touches none of <paramref name="taken"/> on the whole way.</summary>
    public static bool IsFree(Way way, double half, double tall, IReadOnlyList<Rect> taken)
    {
        var length = (way.To - way.From).Length;
        var steps = Math.Max(1, (int)Math.Ceiling(length / 12));
        for (var step = 0; step <= steps; ++step)
        {
            var foot = way.At((double)step / steps);
            // Touching isn't covering.
            var box = new Rect(foot.X - half + 2, foot.Y - tall + 2, half * 2 - 4, tall - 4);
            if (taken.Any(box.IntersectsWith))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Where the bus stops on an edge, how it comes, and how it leaves without turning round; where nothing ahead is free it
    /// backs out the way it came. As near to him as it can. The way out begins straight above where it stops, as high as
    /// there is room to hang in the air while the game loads. Null: no way past what is on the page.
    /// </summary>
    public static (Way In, Way Out, bool Left)? Bus(Ledge ledge, double x, double unit, Size stage, IReadOnlyList<Rect> taken)
    {
        double half = BusHalf * unit, tall = BusTall * unit, y = ledge.Y - unit;
        var stops = new List<double> { x };
        for (var aside = 40d; aside < ledge.Width; aside += 40)
        {
            stops.AddRange(new[] { x - aside, x + aside }.Where(stop => stop >= ledge.Left && stop <= ledge.Right));
        }

        (Way In, Way Out, bool Left)? backs = null;
        foreach (var stop in stops)
        {
            foreach (var left in new[] { true, false })
            {
                // Its open back is behind it: on the right while it flies to the left.
                var ahead = left ? -1 : 1;
                var at = new Point(stop + ahead * SeatAside * unit, y);
                double behind = left ? stage.Width + half : -half, before = left ? -half : stage.Width + half;
                Point[] froms = [new(behind, y - 120), new(behind, y), new(behind, y - 260), new(at.X - ahead * 300, -10), new(at.X - ahead * 120, -10), new(at.X, -10)];
                var into = froms.SelectMany(from => new[] { Way.Landing(from, at), new Way(from, at) }).FirstOrDefault(way => IsFree(way, half, tall, taken));
                if (into == default)
                {
                    continue;
                }

                foreach (var lift in Lifts)
                {
                    var hangs = at with { Y = at.Y - lift * unit };
                    if (!IsFree(new Way(at, hangs), half, tall, taken))
                    {
                        continue;
                    }

                    Point[] tos = [new(before, y - 330), new(before, y - 220), new(before, y - 160), new(before, y - 110), new(before, y - 60), new(at.X + ahead * 380, -10), new(at.X + ahead * 160, -10), new(at.X, -10)];
                    var away = tos.SelectMany(to => new[] { Way.Climbing(hangs, to), new Way(hangs, to) }).FirstOrDefault(way => IsFree(way, half, tall, taken));
                    if (away != default)
                    {
                        return (into, away, left);
                    }
                }

                backs ??= (into, new Way(into.To, into.From, into.Bow), left);
            }
        }

        return backs;
    }

    /// <summary>How far to both sides of the bus at <paramref name="foot"/> nothing is in the way: the sky it flies through.</summary>
    public static Rect Sky(Point foot, double unit, Size stage, IReadOnlyList<Rect> taken)
    {
        double half = BusHalf * unit, tall = BusTall * unit;
        var sky = new Rect(foot.X - half, foot.Y - tall, half * 2, tall);
        var near = taken.Where(box => box.Top < sky.Bottom && box.Bottom > sky.Top).ToArray();
        var from = near.Where(box => box.Left < foot.X).Select(box => box.Right + 4).Append(sky.Left - SkyAside * unit).Append(0).Max();
        var to = near.Where(box => box.Right > foot.X).Select(box => box.Left - 4).Append(sky.Right + SkyAside * unit).Append(stage.Width).Min();
        return new Rect(from, sky.Top, Math.Max(0, to - from), tall);
    }

    /// <summary>From above the window down to a place; null when something is in every way.</summary>
    public static Way? Glide(Point to, double unit, Size stage, IReadOnlyList<Rect> taken, Random random)
    {
        double[] asides = [-420, 420, -280, 280, -140, 140, 0];
        return asides.OrderBy(aside => Math.Abs(aside) < 200 ? 1 : 0).ThenBy(_ => random.Next())
            .Select(aside => new Way(new Point(to.X + aside, -4), to))
            .Where(way => way.From.X > GliderHalf * unit && way.From.X < stage.Width - GliderHalf * unit)
            .Select(way => (Way?)way)
            .FirstOrDefault(way => IsFree(way!.Value, GliderHalf * unit, GliderTall * unit, taken));
    }
}

/// <summary>
/// Where he goes when he is let go in a hurry: worked out whole at the moment he is let go, so he always comes down on one
/// of his places. He bounces off the window's sides and top, twice at most, and off its lower edge when that is no place.
/// </summary>
public sealed record Toss(IReadOnlyList<Point> Points, IReadOnlyList<int> Bounces, Ledge? Ledge)
{
    public const double Step = 16;

    /// <summary>Slower than this is putting down, not throwing.</summary>
    public const double Fast = 520;

    public const int MostBounces = 2;

    private const double Gravity = 1900, TopSpeed = 1900, Keeps = 0.62, Longest = 6000;

    public Point End => Points[^1];

    /// <summary>The speed of the hand just before it let go, in units a second, from its last places.</summary>
    public static Vector Speed(IReadOnlyList<(double At, Point Place)> hand, double now)
    {
        var last = hand.Where(place => now - place.At <= 90).ToArray();
        return last.Length < 2 || last[^1].At - last[0].At < 5 ? default : (last[^1].Place - last[0].Place) * (1000 / (last[^1].At - last[0].At));
    }

    /// <param name="room">Where his feet may be while he flies.</param>
    /// <returns>With no ledge when he came to the lower edge first: he hops on from there.</returns>
    public static Toss Plan(Point from, Vector speed, Rect room, IReadOnlyList<Ledge> ledges)
    {
        if (speed.Length > TopSpeed)
        {
            speed *= TopSpeed / speed.Length;
        }

        var (at, points, bounces) = (from, new List<Point> { from }, new List<int>());
        const double Seconds = Step / 1000;
        while (points.Count * Step < Longest)
        {
            speed.Y += Gravity * Seconds;
            var next = at + speed * Seconds;
            if (next.X < room.Left || next.X > room.Right)
            {
                next.X = next.X < room.Left ? room.Left : room.Right;
                // After the last bounce he slides down the side.
                speed.X = bounces.Count < MostBounces ? -speed.X * Keeps : 0;
                Bounce(points.Count);
            }

            if (next.Y < room.Top)
            {
                next.Y = room.Top;
                speed.Y = -speed.Y * Keeps;
                Bounce(points.Count);
            }

            var (above, below) = (at.Y, next.Y);
            if (speed.Y > 0 && ledges.Where(ledge => ledge.Y >= above && ledge.Y <= below && next.X >= ledge.Left && next.X <= ledge.Right).MinBy(ledge => ledge.Y) is { } ledge)
            {
                points.Add(next with { Y = ledge.Y });
                return new(points, bounces, ledge);
            }

            if (next.Y >= room.Bottom)
            {
                points.Add(next with { Y = room.Bottom });
                return new(points, bounces, null);
            }

            points.Add(next);
            at = next;
        }

        return new(points, bounces, null);

        void Bounce(int point)
        {
            if (bounces.Count < MostBounces && (bounces.Count == 0 || bounces[^1] != point))
            {
                bounces.Add(point);
            }
        }
    }
}

/// <summary>Tells stroking from passing by: the mouse goes back and forth over him.</summary>
public sealed class Petting
{
    /// <summary>So far one way counts as a stroke, and so many turns within the time are petting.</summary>
    public const double Stroke = 9, Within = 1400;

    public const int Turns = 3;

    private readonly Queue<double> _turns = [];
    private double _far;
    private int _way;

    /// <summary>The mouse moved over him; true while he is being petted.</summary>
    public bool Move(double x, double now)
    {
        if (_way == 0)
        {
            (_way, _far) = (1, x);
        }

        if ((x - _far) * _way >= 0)
        {
            _far = x;
        }
        else if (Math.Abs(x - _far) >= Stroke)
        {
            (_way, _far) = (-_way, x);
            _turns.Enqueue(now);
        }

        while (_turns.Count > 0 && now - _turns.Peek() > Within)
        {
            _turns.Dequeue();
        }

        return _turns.Count >= Turns;
    }

    public void Forget()
    {
        _turns.Clear();
        _way = 0;
    }
}

/// <summary>Which way he looks to see something.</summary>
public static class Gaze
{
    public const double Near = 240;

    /// <summary>The animation for the mouse at <paramref name="mouse"/>; plain "idle" when it is far, or right in his face.</summary>
    public static string At(Point eyes, Point? mouse)
    {
        if (mouse is not { } at || (at - eyes).Length is > Near or < 14)
        {
            return "idle";
        }

        var way = at - eyes;
        var angle = Math.Atan2(-way.Y, way.X) * 180 / Math.PI;
        return angle switch
        {
            > -30 and <= 25 => "gaze_right",
            > 25 and <= 65 => "gaze_upright",
            > 65 and <= 115 => "gaze_up",
            > 115 and <= 155 => "gaze_upleft",
            > 155 or <= -150 => "gaze_left",
            _ => "gaze_down",
        };
    }
}
