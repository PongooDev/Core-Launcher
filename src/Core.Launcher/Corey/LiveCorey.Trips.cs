using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Core.Launcher;

/// <summary>Through the air: the bus that takes him along when the game starts, the glider, being thrown; and what the mouse does near him.</summary>
public sealed partial class LiveCorey
{
    private const double BusComes = 1700, HopTakes = 520, BusGoesBack = 1700, StillLoading = 45_000, Hums = 600, BusGoes = 2300, StreakStays = 2600;

    private readonly Petting _petting = new();
    private readonly List<(double At, Point Place)> _hand = [];

    private SpriteView _bus = null!;
    private Trip _trip;
    private double _tripSince, _busWaits, _called = double.NegativeInfinity;
    private (Way In, Way Out, bool Left) _way;
    private Ledge? _boardedFrom;
    private Point _stop;
    private bool _aboard;

    /// <summary>This load has its bus, or its bubble where no bus can come.</summary>
    private bool _loadShown, _loadMoved;

    /// <summary>The game is there and no bus can come: he goes when he has waved.</summary>
    private bool _wavesOff;
    private double _loadSince = double.NaN;
    private int _loadLines;
    private bool _bubbleIsLoad;
    private Point? _petRides;
    private bool _wentAway;
    private bool _arrived;
    private bool _glides;
    private Toss? _toss;
    private Point? _mouse;

    private enum Trip
    {
        None,

        /// <summary>The bus comes; he stands and looks.</summary>
        Comes,
        Hops,

        /// <summary>He sits in it until the game has its window.</summary>
        Waits,
        Goes,

        /// <summary>No game after all: he gets out, and the bus drives back.</summary>
        GetsOut,

        /// <summary>He is with the player: not here, and nothing runs.</summary>
        Away,
    }

    /// <summary>He is about to leave: that is finished even when the game has the focus already.</summary>
    private bool Leaving => _trip is not (Trip.None or Trip.Away);

    private bool MayMove => _parts.Look.Current.Animations && SystemParameters.ClientAreaAnimation;

    private void AttachTrips()
    {
        _bus = new SpriteView(glow: false) { IsHitTestVisible = false, Visibility = Visibility.Hidden };
        Panel.SetZIndex(_bus, -2);
        _stage.Children.Add(_bus);
        _stage.Loaded += (_, _) =>
        {
            if (Window.GetWindow(_stage) is { } window)
            {
                window.PreviewMouseMove += (_, e) => LookAt(e.GetPosition(_stage));
                window.MouseLeave += (_, _) => LookAt(null);
            }
        };
        View.MouseMove += (_, e) =>
        {
            if (_pressed is null)
            {
                Stroke(e.GetPosition(_stage).X);
            }
        };
        View.MouseLeave += (_, _) => _petting.Forget();
    }

    // ---- The bus

    /// <summary>A game is loading: the bus comes and waits with him in it. Where none can come he only says so.</summary>
    private void ShowLoading()
    {
        if (!_parts.Activity.GameLoading || _loadShown || !Shown || _held > 0 || !_parts.Activity.Awake || _trip != Trip.None || View.Opacity <= 0 || _moving == Moving.Carried)
        {
            return;
        }

        EndPeek();
        if (_moving == Moving.Air)
        {
            // Once he has landed.
            return;
        }

        _loadShown = true;
        if (double.IsNaN(_loadSince))
        {
            _loadSince = Now;
        }

        if (Depart())
        {
            return;
        }

        if (MayMove && !_loadMoved)
        {
            // No way for the bus to where he stands: to an edge where it can stop, once.
            _loadMoved = true;
            foreach (var ledge in _ledges.OrderBy(ledge => (new Point(ledge.Clamp(View.Foot.X), ledge.Y) - View.Foot).Length))
            {
                var foot = new Point(ledge.Clamp(View.Foot.X), ledge.Y);
                if (ledge != _ledge && Flights.Bus(ledge, foot.X, View.Unit, Stage, _flown) is not null)
                {
                    _loadShown = false;
                    GoTo(foot);
                    _ledge = ledge;
                    return;
                }
            }
        }

        Clock.Update();
    }

    /// <summary>What he says while it loads. Returns when the next is due.</summary>
    private double TellLoading(double now)
    {
        if (!_parts.Activity.GameLoading || !_loadShown || _held > 0)
        {
            return double.PositiveInfinity;
        }

        var due = _loadLines switch { 0 => _loadSince, 1 => _loadSince + StillLoading, _ => double.PositiveInfinity };
        if (now < due)
        {
            return due;
        }

        Say(_loadLines++ == 0 ? "Loading Fortnite. This can take a minute." : "Still loading. It's a big game.");
        _bubbleIsLoad = true;
        return _loadLines == 1 ? Math.Max(now, _loadSince + StillLoading) : double.PositiveInfinity;
    }

    /// <summary>The player starts the game. False: nothing may fly now, so he only waves.</summary>
    private bool Depart()
    {
        if (!MayMove || _held > 0 || !Shown || Leaving)
        {
            return false;
        }

        if (!_parts.Activity.Awake || _moving == Moving.Carried || View.Opacity <= 0)
        {
            if (_parts.Activity.GameLoading)
            {
                return false;
            }

            // Nobody saw him go.
            Leave();
            return true;
        }

        StopParty();
        if (_moving == Moving.Air)
        {
            // First he lands.
            _called = Now;
            return true;
        }

        _stale = true;
        Look();
        if (_ledge is null || Flights.Bus(_ledge, View.Foot.X, View.Unit, new Size(_stage.ActualWidth, _stage.ActualHeight), _flown) is not { } way)
        {
            return false;
        }

        CloseBubble();
        _boardedFrom = _ledge;
        (_way, _trip, _tripSince, _busWaits, _moving, _afterWalk, _aboard) = (way, Trip.Comes, Now, 0, Moving.No, null, false);
        View.IsHitTestVisible = false;
        View.Play(way.Left ? "gaze_right" : "gaze_left", Now);
        _bus.Mirror = way.Left;
        _bus.MoveTo(way.In.From);
        _bus.Play("bus", Now);
        _bus.Visibility = Visibility.Visible;
        Clock.Update();
        return true;
    }

    /// <summary>The page under the waiting bus changed: it stands on another free place at once, or there is none and he is back on the page.</summary>
    private void WaitElsewhere()
    {
        _stale = true;
        _ledge = null;
        Look();
        CloseBubble();
        foreach (var ledge in _ledges.OrderBy(ledge => Math.Abs(ledge.Y - _stop.Y) + Math.Abs(ledge.Clamp(_stop.X) - _stop.X)))
        {
            if (Flights.Bus(ledge, ledge.Clamp(_stop.X), View.Unit, Stage, _flown) is { } way)
            {
                (_way, _trip, _tripSince, _boardedFrom, _aboard) = (way, Trip.Waits, Now, ledge, true);
                _bus.Mirror = way.Left;
                _bus.MoveTo(way.In.To);
                _stop = new Point(ledge.Clamp(Seat.X), ledge.Y);
                View.Play("ride_wait", Now);
                View.IsHitTestVisible = false;
                Clock.Update();
                return;
            }
        }

        EndTrip();
        _loadShown = true;
        Appear();
    }

    /// <summary>Waiting, it stands still but for its engine, a few pictures a second.</summary>
    private double UpdateWait(double now)
    {
        var (half, tall) = (Flights.BusHalf * View.Unit, Flights.BusTall * View.Unit);
        if (_stale && now - _lookedAt > 500)
        {
            Look();
            var edge = _boardedFrom is { } from ? _ledges.FirstOrDefault(ledge => ledge.Element == from.Element && ledge.Name == from.Name && Math.Abs(ledge.Y - from.Y) < 2) : null;
            if (edge is null || !Flights.IsFree(new Way(_way.In.To, _way.In.To), half, tall, _flown) || !Flights.IsFree(_way.Out, half, tall, _flown))
            {
                WaitElsewhere();
                return now;
            }
        }

        var hum = Math.Floor((now - _tripSince) / Hums);
        _bus.MoveTo(_way.In.To with { Y = _way.In.To.Y - hum % 2 * View.Unit });
        _bus.Play("bus_wait", now);
        Place(Seat);
        _petRides = PetSeat;

        return new[] { _tripSince + (hum + 1) * Hums, _bus.Update(now), TellLoading(now), _bubbleUntil }.Min();
    }

    private double UpdateTrip(double now)
    {
        var (loading, playing) = (_parts.Activity.GameLoading, _parts.Activity.GameRunning);
        if (!loading && !playing && (_trip == Trip.Waits || (_trip == Trip.Comes && now >= _busWaits)))
        {
            CloseBubble();
            (_trip, _tripSince, _petRides) = (Trip.GetsOut, now, null);
            _way.In = new Way(_way.In.From, _bus.Foot);
            _from = View.Foot;
            View.Play(_aboard ? "jump" : "idle", now, again: true);
        }

        var into = now - _tripSince;
        switch (_trip)
        {
            case Trip.Comes:
                var part = Math.Min(1, into / BusComes);
                BusAt(_way.In.From + (_way.In.To - _way.In.From) * (1 - (1 - part) * (1 - part)), now);
                if (part >= 1 && now >= _busWaits)
                {
                    CloseBubble();
                    (_trip, _tripSince, _from, _stop) = (Trip.Hops, now, View.Foot, View.Foot);
                    _ledge = null;
                    _petRides = PetSeat;
                    View.Play("jump", now, again: true);
                }

                break;
            case Trip.Hops:
                BusAt(_way.In.To, now);
                var hop = Math.Clamp((into - 110) / (HopTakes - 110), 0, 1);
                var to = Seat;
                Place(new Point(_from.X + (to.X - _from.X) * hop, _from.Y + (to.Y - _from.Y) * hop - 4 * 40 * hop * (1 - hop)));
                if (hop >= 1)
                {
                    (_trip, _tripSince, _aboard) = (Trip.Waits, now, true);
                    View.Play("ride_wait", now);
                    return now;
                }

                break;
            case Trip.Waits when !playing:
                return UpdateWait(now);
            case Trip.Waits:
                CloseBubble();
                (_trip, _tripSince) = (Trip.Goes, now);
                _bus.Play("bus", now);
                View.Play("ride", now);
                break;
            case Trip.GetsOut:
                var down = _aboard ? Math.Clamp((into - 110) / (HopTakes - 110), 0, 1) : 1;
                if (_aboard)
                {
                    Place(new Point(_from.X + (_stop.X - _from.X) * down, _from.Y + (_stop.Y - _from.Y) * down - 4 * 30 * down * (1 - down)));
                    if (down >= 1)
                    {
                        _aboard = false;
                        View.Play("land", now, again: true);
                        _tripSince = now - HopTakes;
                    }
                }

                var back = Math.Clamp((into - HopTakes) / BusGoesBack, 0, 1);
                BusAt(_way.In.To + (_way.In.From - _way.In.To) * back * back, now);
                if (back >= 1)
                {
                    EndTrip();
                    (_ledge, _stale, _until) = (_boardedFrom, true, now + 200);
                    return now;
                }

                break;
            case Trip.Goes:
                var gone = Math.Min(1, into / BusGoes);
                BusAt(_way.Out.From + (_way.Out.To - _way.Out.From) * gone * gone, now);
                Place(Seat);
                _petRides = PetSeat;
                if (gone >= 1)
                {
                    Leave();
                    return double.PositiveInfinity;
                }

                break;
        }

        return Math.Min(now + 16, _bus.Update(now));
    }

    private void BusAt(Point foot, double now) => _bus.MoveTo(foot with { Y = foot.Y + Math.Sin(now / 300) * 1.5 - 1.5 });

    private Point Seat => new(_bus.Foot.X + (_way.Left ? 1 : -1) * Flights.SeatAside * View.Unit, _bus.Foot.Y - Flights.SeatUp * View.Unit);

    /// <summary>The llama rides on the roof.</summary>
    private Point PetSeat => new(_bus.Foot.X + (_way.Left ? -1 : 1) * 11 * View.Unit, _bus.Foot.Y - 17 * View.Unit);

    /// <summary>Out of sight until the player is back.</summary>
    private void Leave()
    {
        CloseBubble();
        (_trip, _moving, _ledge, _petRides, _then, _wavesOff) = (Trip.Away, Moving.No, null, null, null, false);
        // The player may still be at the launcher while the game loads: that is not coming back.
        _wentAway = !_parts.Activity.Focused;
        _bus.Visibility = Visibility.Hidden;
        View.Opacity = 0;
        View.IsHitTestVisible = false;
        Moved?.Invoke();
        // Now it may stand still.
        OnActivity();
    }

    /// <summary>Something else needs him (the tour, his switch): the trip never was.</summary>
    private void EndTrip()
    {
        if (_trip != Trip.None)
        {
            (_trip, _petRides, _ledge, _until) = (Trip.None, null, null, 0);
            _bus.Visibility = Visibility.Hidden;
            View.IsHitTestVisible = View.Opacity > 0;
            // Still loading when he is free again: it comes once more.
            _loadShown = false;
        }

        _called = double.NegativeInfinity;
    }

    /// <summary>The launcher's state changed while he is on his way or away.</summary>
    private void OnActivityTrip()
    {
        var activity = _parts.Activity;
        if (Leaving && (!MayMove || (activity.Minimized && !activity.GameLoading)))
        {
            // Nobody saw the rest. While it loads he just waits on, and is there when the player is back.
            if (activity.GameRunning)
            {
                Leave();
            }
            else
            {
                EndTrip();
            }
        }

        _wavesOff &= activity.GameRunning;
        if (!activity.GameLoading)
        {
            if (_bubbleIsLoad && _trip == Trip.None)
            {
                CloseBubble();
            }

            (_loadShown, _loadMoved, _loadSince, _loadLines) = (false, false, double.NaN, 0);
        }

        if (_trip != Trip.Away)
        {
            return;
        }

        _wentAway |= !activity.Focused;
        if (activity.Focused && (_wentAway || !activity.GameRunning))
        {
            EndTrip();
            // He comes back the way he comes at the launcher's start.
            _arrived = false;
        }
    }

    // ---- The glider

    /// <summary>Once per start and after a game he comes down on the glider. False: he may not, or something is in the way.</summary>
    private bool GlideTo(Point foot, Ledge ledge)
    {
        if (_arrived)
        {
            return false;
        }

        _arrived = true;
        // The wing is wider than he is: beside a text there is room for him but not for it, so other places on the edge count too.
        var feet = Enumerable.Range(0, 9).Select(part => foot with { X = ledge.Left + ledge.Width * part / 8 }).OrderBy(other => Math.Abs(other.X - foot.X)).Prepend(foot);
        if (feet.Select(at => Flights.Glide(at, View.Unit, new Size(_stage.ActualWidth, _stage.ActualHeight), _flown, _random)).FirstOrDefault(found => found is not null) is not { } way)
        {
            return false;
        }

        Place(way.From);
        (_from, _to, _then, _since, _arc, _waveAfter, _glides, _toss) = (way.From, way.To, null, Now, 0, true, true, null);
        _takes = 1400 + (way.To - way.From).Length * 2;
        _moving = Moving.Air;
        View.IsHitTestVisible = false;
        View.Play("glide", Now, again: true);
        Clock.Update();
        return true;
    }

    /// <summary>Swings from side to side, less and less, and slows down before the ground.</summary>
    private Point Gliding(double part)
    {
        var down = part * (1.25 - 0.25 * part);
        return new Point(_from.X + (_to.X - _from.X) * part + Math.Sin(part * Math.PI * 4) * 12 * (1 - part), _from.Y + (_to.Y - _from.Y) * down);
    }

    // ---- Thrown

    private void Hand(Point place)
    {
        _hand.Add((Now, place));
        if (_hand.Count > 12)
        {
            _hand.RemoveAt(0);
        }
    }

    /// <summary>Let go while the hand was fast. False: he was put down.</summary>
    private bool TossIt()
    {
        var speed = Toss.Speed(_hand, Now);
        _hand.Clear();
        return Animate && speed.Length >= Toss.Fast && Fly(speed);
    }

    private bool Fly(Vector speed)
    {
        double aside = 12 * View.Unit, up = 24 * View.Unit;
        if (_stage.ActualWidth <= aside * 2 || _stage.ActualHeight <= up)
        {
            return false;
        }

        _toss = Toss.Plan(View.Foot, speed, new Rect(aside, up, _stage.ActualWidth - aside * 2, _stage.ActualHeight - up), _ledges);
        (_from, _to, _then, _since, _ledge, _waveAfter) = (View.Foot, _toss.End, null, Now, _toss.Ledge, false);
        _moving = Moving.Air;
        View.IsHitTestVisible = false;
        View.Play("tumble", Now, again: true);
        Clock.Update();
        return true;
    }

    private double UpdateToss(Toss toss, double now)
    {
        var step = (int)((now - _since) / Toss.Step);
        if (step < toss.Points.Count - 1)
        {
            if (toss.Bounces.Any(bounce => bounce <= step && bounce > step - 3) && View.Animation == "tumble")
            {
                View.Play("bump", now, again: true);
            }

            Place(toss.Points[step]);
            return now + Toss.Step;
        }

        _toss = null;
        Place(toss.End);
        if (toss.Ledge is null)
        {
            // The lower edge is no place here: up again, to the nearest one.
            _moving = Moving.No;
            _stale = true;
            Look();
            if (CoreyPlaces.Nearest(_ledges, toss.End) is not { } ledge)
            {
                Appear();
                return now;
            }

            Jump(new Point(ledge.Clamp(toss.End.X), ledge.Y), null);
            _landing = Drops.Reaction(0, thrown: true);
            _ledge = ledge;
            return now;
        }

        _moving = Moving.No;
        View.IsHitTestVisible = true;
        _stale = true;
        React(Drops.Reaction(0, thrown: true), now);
        return now;
    }

    // ---- The mouse near him

    private void Stroke(double x)
    {
        if (!_petting.Move(x, Now) || _moving is not (Moving.No or Moving.Walk) || Partying || _held > 0 || _trip != Trip.None)
        {
            return;
        }

        // The hearts go where "Need help?" was.
        if (_bubbleIsHover)
        {
            CloseBubble();
        }

        (_moving, _afterWalk) = (Moving.No, null);
        View.Play("petted", Now);
        _until = Now + 1500;
        Clock.Update();
    }

    /// <summary>Only while he just stands: what he does otherwise he looks at himself.</summary>
    private void LookAt(Point? mouse)
    {
        _mouse = mouse;
        if (MouseIsNear)
        {
            Startle();
        }

        if (Shown && Animate && _held == 0 && _trip == Trip.None && _moving == Moving.No && (View.Animation == "idle" || View.Animation.StartsWith("gaze")) && Standing() is var pose && pose != View.Animation)
        {
            View.Play(pose, Now);
            Clock.Update();
        }
    }

    /// <summary>Standing still, his eyes on the mouse when it is near.</summary>
    private string Standing() => Animate ? Gaze.At(new Point(View.Foot.X, View.Foot.Y - 18 * View.Unit), _mouse) : "idle";

    // ---- For the pictures

    internal void DepartForPicture() => Depart();

    internal bool IsWaiting => _trip == Trip.Waits;

    internal Rect BusBox => new(_bus.Foot.X - Flights.BusHalf * View.Unit, _bus.Foot.Y - Flights.BusTall * View.Unit, Flights.BusHalf * 2 * View.Unit, Flights.BusTall * View.Unit);

    /// <summary>After <see cref="Covers"/>.</summary>
    internal bool CoversWithBus() => _flown.Any(Rect.Inflate(BusBox, -1, -1).IntersectsWith);

    internal bool BusIsHere => _bus.Visibility == Visibility.Visible;

    internal bool IsAway => _trip == Trip.Away;

    internal void ThrowForPicture(Point from, Vector speed)
    {
        _moving = Moving.Carried;
        Place(from);
        _stale = true;
        Look();
        Fly(speed);
    }

    internal void MouseForPicture(Point? at) => LookAt(at);

    internal void PetForPicture()
    {
        for (var turn = 0; turn < 5; ++turn)
        {
            Stroke(turn % 2 * 30);
        }
    }
}
