using System.Windows;
using System.Windows.Threading;

namespace Core.Launcher;

/// <summary>What he does with time on his hands: music, and the <see cref="Pastimes"/>. News, a bubble, a hand or the tour end it at once.</summary>
public sealed partial class LiveCorey
{
    private bool _music;
    private bool? _heard;
    private Pastimes _pastimes = null!;
    private (Point Out, Point In) _side;
    private Point _cameFrom;

    private void AttachPastimes()
    {
        _pastimes = new Pastimes(_random);
        ListenToMusic();
        // After the music's own change is through.
        _parts.Music.Changed += () => _stage.Dispatcher.BeginInvoke(DispatcherPriority.Background, ListenToMusic);
        _parts.Activity.Changed += () => _stage.Dispatcher.BeginInvoke(DispatcherPriority.Background, ListenToMusic);
    }

    /// <summary>Muted, the headphones come off at once.</summary>
    private void ListenToMusic() => TakeOffWhenQuiet(_music = _heard ?? _parts.Music.Playing);

    /// <summary>For the pictures, where nothing plays.</summary>
    internal void HearMusic(bool? playing)
    {
        _heard = playing;
        ListenToMusic();
    }

    private void TakeOffWhenQuiet(bool playing)
    {
        if (!playing && View.Animation == "headphones")
        {
            View.Play("idle", Now);
            _until = Now + 1000;
            Clock.Update();
        }
    }

    private bool MouseIsNear => _mouse is { } mouse && (mouse - new Point(View.Foot.X, View.Foot.Y - 12 * View.Unit)).Length < Pastimes.Startles;

    private Size Stage => new(_stage.ActualWidth, _stage.ActualHeight);

    /// <summary>Every minute or two something bigger, where there is room for it. False: not now.</summary>
    private bool PassTime(double now)
    {
        if (_ledge is not { } ledge || _updating || CoreyMind.IsNight(_time.GetLocalNow().DateTime) || !_pastimes.IsDue(now))
        {
            return false;
        }

        var side = Pastimes.Side(Stage, View.Foot, View.Unit, _taken, _random);
        var places = Pastimes.All.ToDictionary(pastime => pastime, pastime => pastime == Pastimes.Peek ? side is null ? null : View.Foot.X
            : pastime == Pastimes.Fish ? Pastimes.Place(pastime, ledge, View.Foot.X, View.Unit, _taken) ?? Pastimes.Place(Pastimes.Pond, ledge, View.Foot.X, View.Unit, _taken)
            : pastime == Pastimes.Bush && MouseIsNear ? null : Pastimes.Place(pastime, ledge, View.Foot.X, View.Unit, _taken));
        if (_pastimes.Next(now, [.. Pastimes.All.Where(pastime => places[pastime] is not null)]) is not { } chosen)
        {
            return false;
        }

        if (chosen == Pastimes.Peek)
        {
            GoPeek(side!.Value);
        }
        else
        {
            var overEdge = Pastimes.Place(Pastimes.Fish, ledge, View.Foot.X, View.Unit, _taken) is not null;
            Begin(chosen == Pastimes.Fish ? _pastimes.Catch(overEdge) : chosen.Name, places[chosen]!.Value);
        }

        return true;
    }

    /// <summary>Walks to the place first, if he isn't there.</summary>
    private void Begin(string animation, double x)
    {
        // In the bush he waits a while for somebody.
        var ms = CoreySheet.Shared.Anims[animation].Length + (animation == "bush_in" ? 9000 + _random.Next(6000) : 0);
        if (Math.Abs(x - View.Foot.X) < View.Unit)
        {
            View.Play(animation, Now, again: true);
            _until = Now + ms;
            return;
        }

        _afterWalk = new(animation, ms);
        WalkTo(x);
    }

    private static bool IsPastime(string animation) => Sitting.IsSitting(animation) || animation is "ramp" or "chest" or "campfire" || animation.StartsWith("fish") || animation.StartsWith("pond") || animation.StartsWith("bush");

    /// <summary>Something else wants him: whatever he was playing at is gone at once.</summary>
    private void StopPastime()
    {
        EndPeek();
        _sitting.GetUp(Now);
        if (_afterWalk is { } going && IsPastime(going.Animation))
        {
            (_afterWalk, _moving) = (null, Moving.No);
        }

        if (IsPastime(View.Animation) && _moving == Moving.No)
        {
            View.Play("idle", Now);
            _until = Now + 1000;
        }
    }

    /// <summary>Jumps out of the bush. False: he isn't in it.</summary>
    private bool Startle()
    {
        if (View.Animation is not ("bush" or "bush_in") || _moving != Moving.No)
        {
            return false;
        }

        View.Play("bush_out", Now, again: true);
        _until = Now + CoreySheet.Shared.Anims["bush_out"].Length + 1320;
        Clock.Update();
        return true;
    }

    // ---- From behind the window's side

    private void GoPeek((Point Out, Point In) side)
    {
        (_side, _cameFrom, _ledge) = (side, View.Foot, null);
        Jump(side.Out, () =>
        {
            if (_waiting.Count > 0 || _called > Now - 3000 || _held > 0)
            {
                GoNear(_cameFrom);
                return;
            }

            (_moving, _since) = (Moving.Peeks, Now);
            View.IsHitTestVisible = false;
            View.Play("peek", Now, again: true);
        });
    }

    private double UpdatePeek(double now)
    {
        const double Comes = 420, Looks = 3400, Goes = 320;
        var into = now - _since;
        if (into >= Comes + Looks + Goes)
        {
            EndPeek();
            return now;
        }

        var part = into < Comes ? into / Comes : into < Comes + Looks ? 1 : 1 - (into - Comes - Looks) / Goes;
        Place(_side.Out + (_side.In - _side.Out) * (part * (2 - part)));
        return part < 1 ? now + 16 : _since + Comes + Looks;
    }

    /// <summary>Back to where he was.</summary>
    private void EndPeek()
    {
        if (_moving == Moving.Peeks)
        {
            _moving = Moving.No;
            _stale = true;
            GoNear(_cameFrom);
        }
    }

    // ---- For the pictures

    /// <summary>Starts one now; false when this page has no room for it.</summary>
    internal bool PassTimeForPicture(Pastime pastime, string? animation = null)
    {
        _stale = true;
        Look();
        if (pastime == Pastimes.Peek)
        {
            if (Pastimes.Side(Stage, View.Foot, View.Unit, _taken, _random) is not { } side)
            {
                return false;
            }

            GoPeek(side);
            return true;
        }

        if (_ledge is null || Pastimes.Place(pastime, _ledge, View.Foot.X, View.Unit, _taken) is not { } x)
        {
            return false;
        }

        Place(View.Foot with { X = x });
        Begin(animation ?? pastime.Name, x);
        Clock.Update();
        return true;
    }
}
