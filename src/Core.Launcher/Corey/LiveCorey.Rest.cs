using System.Windows;

namespace Core.Launcher;

/// <summary>Being held and let go, and sitting down.</summary>
public sealed partial class LiveCorey
{
    private readonly Petting _shakenAside = new(), _shakenUp = new();
    private Drops _drops = null!;
    private Sitting _sitting = null!;
    private double _tightUntil;

    /// <summary>What he does when he comes down; null = he just lands.</summary>
    private string? _landing;

    private void AttachRest() => (_drops, _sitting) = (new Drops(_random), new Sitting(_random));

    // ---- Held and let go

    private bool Reacting => View.Animation.StartsWith("drop_");

    /// <summary>Shaken, he holds on tight, for a moment longer than it lasts.</summary>
    private void Shake(Point hand)
    {
        var (aside, up) = (_shakenAside.Move(hand.X, Now), _shakenUp.Move(hand.Y, Now));
        if (aside || up)
        {
            _tightUntil = Now + 500;
            View.Play("carried_tight", Now);
            Clock.Update();
        }
    }

    private double UpdateCarried(double now)
    {
        if (View.Animation != "carried_tight")
        {
            return double.PositiveInfinity;
        }

        if (now >= _tightUntil)
        {
            View.Play("carried", now);
            return double.PositiveInfinity;
        }

        return _tightUntil;
    }

    private void React(string reaction, double now)
    {
        View.Play(reaction, now, again: true);
        _until = now + CoreySheet.Shared.Anims[reaction].Length;
        if (_waiting.Count == 0 && _drops.Say() is { } words)
        {
            Say(words);
            _bubbleUntil = now + Drops.WordsStay;
        }
    }

    // ---- Sitting

    /// <summary>Goes on sitting, gets up, or sits down when it is time. False: he is on his feet and stays so.</summary>
    private bool Rest(double now, IReadOnlyList<Ledge> seats)
    {
        if (_ledge is null || _updating || CoreyMind.IsNight(_time.GetLocalNow().DateTime))
        {
            return false;
        }

        if (Sitting.IsSitting(View.Animation))
        {
            if (now < _sitting.Until)
            {
                var next = _sitting.Next(View.Animation.StartsWith("sit"), now);
                View.Play(next.Animation, now, again: true);
                _until = now + (next.Ms > 0 ? next.Ms : CoreySheet.Shared.Anims[next.Animation].Length);
                return true;
            }

            View.Play("ground_up", now, again: true);
            _until = now + CoreySheet.Shared.Anims["ground_up"].Length;
            return true;
        }

        if (!_sitting.IsDue(now))
        {
            return false;
        }

        _sitting.SitDown(now);
        var x = View.Foot.X;
        if (seats.Count > 0)
        {
            // To the nearest place with nothing under his legs.
            Begin("sit_swing", seats.Select(seat => seat.Clamp(x)).MinBy(seat => Math.Abs(seat - x)));
        }
        else
        {
            Begin("ground_down", x);
        }

        return true;
    }

    // ---- For the pictures

    internal void SitDownForPicture(string animation)
    {
        _sitting.SitDown(Now);
        Do(animation);
    }

    internal void ShakeForPicture()
    {
        for (var turn = 0; turn < 6; ++turn)
        {
            Shake(new Point(turn % 2 * 60, 0));
        }
    }

    internal void PickUpForPicture(Point foot)
    {
        CloseBubble();
        _moving = Moving.Carried;
        _ledge = null;
        View.Play("carried", Now, again: true);
        Place(foot);
        Clock.Update();
    }
}
