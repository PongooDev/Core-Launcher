using System.Windows;

namespace Core.Launcher;

/// <summary>What the pet knows about Corey right now.</summary>
/// <param name="Rides">Its place on the bus.</param>
/// <param name="Edge">The edge he stands on; null in the air, in somebody's hand, or gone.</param>
public readonly record struct PetSees(bool Here, bool Animate, Ledge? Edge, double X, bool Party, bool Sleeps, Point? Rides = null, bool Sits = false);

/// <summary>
/// The llama of a 60 day streak. It keeps a little way beside Corey on the same edge, jumps after him, dances and sleeps
/// when he does, and takes no clicks. It uses Corey's clock, so it stops when he does.
/// </summary>
public sealed class CoreyPet : IActor
{
    /// <summary>How far from him: near enough to be his, far enough not to stand in him.</summary>
    public const double Near = 70, Far = 114, Beside = 80;

    /// <summary>The least there must be on a short edge.</summary>
    public const double Tight = 46;

    private const double Step = 38;

    private readonly Func<PetSees> _look;
    private Ledge? _edge;
    private Point _from, _to;
    private double _since, _takes;
    private bool _walks, _jumps, _rides;

    public CoreyPet(Func<PetSees> look)
    {
        _look = look;
        View = new SpriteView(glow: false) { IsHitTestVisible = false, Visibility = Visibility.Hidden };
    }

    public SpriteView View { get; }

    /// <summary>
    /// Where it should stand on an edge from <paramref name="left"/> to <paramref name="right"/>: where it is while that is
    /// fine, else beside him, on its own side when there is room. A short edge brings it closer, half behind him. Null: not
    /// even that fits.
    /// </summary>
    public static double? Place(double left, double right, double corey, double? pet)
    {
        var free = new[] { corey - Beside, corey + Beside }.Select(side => Math.Clamp(side, left, right)).OrderBy(side => Math.Abs(side - (pet ?? corey - 1))).ToArray();
        var good = free.Where(side => Math.Abs(side - corey) >= Near).ToArray();
        var best = good.Length > 0 ? good[0] : free.MaxBy(side => Math.Abs(side - corey));
        var room = Math.Min(Near, Math.Abs(best - corey));
        if (room < Tight)
        {
            return null;
        }

        return pet is { } now && now >= left && now <= right && Math.Abs(now - corey) is var away && away >= room - 1 && away <= Far ? now : best;
    }

    public void Hide()
    {
        View.Visibility = Visibility.Hidden;
        (_edge, _walks, _jumps, _rides) = (null, false, false, false);
    }

    public double Update(double now)
    {
        var sees = _look();
        if (!sees.Here)
        {
            Hide();
            return double.PositiveInfinity;
        }

        if (sees.Rides is { } seat && !_rides && View.Visibility == Visibility.Visible)
        {
            // Up on the roof; from there on it goes where the bus goes.
            (_rides, _from, _since, _takes, _walks, _jumps) = (true, View.Foot, now, 480, false, true);
            View.Play("llama_jump", now, again: true);
        }

        if (_rides && sees.Rides is { } roof)
        {
            _to = roof;
            if (_jumps)
            {
                return Jump(now);
            }

            View.MoveTo(roof);
            return View.Update(now);
        }

        if (_rides)
        {
            Hide();
        }

        if (_jumps && sees.Animate)
        {
            return Jump(now);
        }

        _jumps = false;
        if (sees.Edge is not { } edge)
        {
            // He is on his way somewhere: it waits and looks.
            _walks = false;
            return View.Visibility == Visibility.Visible ? Do("llama_idle", now, sees.Animate) : double.PositiveInfinity;
        }

        var moved = _edge is null || _edge.Element != edge.Element || _edge.Name != edge.Name
            // The next free part of the same edge: something is in between, so it jumps.
            || View.Foot.X < edge.Left - Far || View.Foot.X > edge.Right + Far;
        var shown = View.Visibility == Visibility.Visible;
        if (Place(edge.Left, edge.Right, sees.X, shown && !moved ? View.Foot.X : null) is not { } x)
        {
            Hide();
            return double.PositiveInfinity;
        }

        var to = new Point(x, edge.Y);
        if (!shown || !sees.Animate)
        {
            _edge = edge;
            View.Visibility = Visibility.Visible;
            View.MoveTo(to);
            View.Mirror = sees.X < x;
            _walks = false;
            return Do("llama_idle", now, sees.Animate);
        }

        if (moved)
        {
            (_edge, _from, _to, _since, _walks, _jumps) = (edge, View.Foot, to, now, false, true);
            _takes = Math.Clamp(380 + (to - _from).Length * 0.55, 420, 900);
            View.Mirror = to.X < _from.X;
            View.Play("llama_jump", now, again: true);
            return now;
        }

        // The edge itself may have moved: it stays on it.
        _edge = edge;
        if (Math.Abs(View.Foot.X - x) > 0.5)
        {
            if (!_walks)
            {
                (_walks, _since, _from) = (true, now, View.Foot);
            }

            View.Mirror = x < _from.X;
            var steps = Math.Floor((now - _since) / Step + 0.01);
            var gone = Math.Min(Math.Abs(x - _from.X), steps * View.Unit);
            View.MoveTo(new Point(_from.X + Math.Sign(x - _from.X) * gone, edge.Y));
            View.Play("llama_walk", now);
            return Math.Min(View.Update(now), _since + (steps + 1) * Step);
        }

        _walks = false;
        View.MoveTo(to);
        View.Mirror = sees.X < x;
        return Do(sees.Party ? "llama_dance" : sees.Sleeps ? "llama_sleep" : sees.Sits ? "llama_sit" : "llama_idle", now, true);
    }

    private double Jump(double now)
    {
        var part = Math.Clamp((now - _since) / _takes, 0, 1);
        var at = _from + (_to - _from) * part;
        View.MoveTo(new Point(at.X, at.Y - 4 * 50 * part * (1 - part)));
        if (part >= 1)
        {
            _jumps = false;
            View.Play("llama_idle", now);
        }

        View.Update(now);
        return now + (part >= 1 ? 0 : 16);
    }

    private double Do(string animation, double now, bool moves)
    {
        View.Play(animation, now);
        return moves ? View.Update(now) : double.PositiveInfinity;
    }
}
