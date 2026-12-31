using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>
/// Corey himself: where he is, what he does, and what a mouse does to him. He stays on <see cref="CoreyPlaces"/>, so never
/// on a control. The tour, the intro, the pet and the wardrobe use <see cref="Hold"/>, <see cref="GoTo"/>,
/// <see cref="Do"/>, <see cref="Wear"/> and <see cref="Clock"/> (LiveCorey.Extras.cs).
/// </summary>
public sealed partial class LiveCorey : ICorey, IActor
{
    /// <summary>One of his pixels this often while he walks.</summary>
    private const double WalkStep = 45;

    private const double Fall = 2600, DragFrom = 5, BubbleStays = 7000, QuestionStays = 30000, BubbleAfterHover = 900;

    private static readonly string[] Greetings = ["Need help?", "Hey! Need a hand?", "Stuck? Ask me."];

    private readonly Random _random;
    private readonly TimeProvider _time;
    private readonly CoreyMind _mind;
    private readonly CoreyParty _party;
    private readonly List<(CoreyNews News, string Detail)> _waiting = [];

    private Canvas _stage = null!;
    private LauncherParts _parts = null!;
    private MainViewModel _model = null!;
    private Confetti _confetti = null!;
    private Visual? _root;

    private List<Ledge> _ledges = [];
    private List<Rect> _taken = [], _flown = [];
    private Ledge? _ledge;
    private bool _stale = true;
    private double _lookedAt = double.NegativeInfinity;

    private Moving _moving;
    private Point _from, _to;
    private double _since, _takes, _arc;
    private double _until;
    private Action? _then;
    private Doing? _afterWalk;
    private bool _updating;
    private int _held;

    private Point? _pressed;
    private bool _over;
    private double _bubbleUntil = double.PositiveInfinity;
    private bool _bubbleIsHover;
    private double _nextBurst;
    private int _konami;

    private enum Moving
    {
        No,
        Walk,
        Air,
        Carried,

        /// <summary>He looks in from behind the window's side.</summary>
        Peeks,
    }

    public LiveCorey(Random? random = null, TimeProvider? time = null)
    {
        _random = random ?? new Random();
        _time = time ?? TimeProvider.System;
        _mind = new CoreyMind(_random);
        _party = new CoreyParty(_random);
    }

    /// <summary>The timer the whole stage shares.</summary>
    public CoreyClock Clock { get; } = new();

    public SpriteView View { get; private set; } = null!;

    public CoreyBubble Bubble { get; private set; } = null!;

    public bool Partying => _party.On;

    /// <summary>The season's own small idle, from his look.</summary>
    public string LookIdle { get; private set; } = "idle";

    /// <summary>The ledge he is on, for who follows him.</summary>
    public Ledge? Ledge => _ledge;

    public bool Shown => View.Visibility == Visibility.Visible;

    /// <summary>He moved or went out of sight.</summary>
    public event Action? Moved;

    private bool Animate => _parts.Activity.Animate || (Leaving && MayMove && !_parts.Activity.Minimized);

    private double Now => Clock.Now;

    public void Attach(Canvas stage, LauncherParts parts, MainViewModel model)
    {
        (_stage, _parts, _model) = (stage, parts, model);
        View = new SpriteView { Visibility = Visibility.Hidden, Opacity = 0, IsHitTestVisible = false, Cursor = Cursors.Hand };
        _confetti = new Confetti(_random);
        Bubble = new CoreyBubble();
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(View, true);
        System.Windows.Automation.AutomationProperties.SetName(View, "Corey");
        Panel.SetZIndex(_confetti, 5);
        Panel.SetZIndex(Bubble, 10);
        stage.Children.Add(_confetti);
        stage.Children.Add(View);
        stage.Children.Add(Bubble);

        View.MouseEnter += (_, _) => OnOver(true);
        View.MouseLeave += (_, _) => OnOver(false);
        View.MouseLeftButtonDown += OnDown;
        View.MouseMove += OnMove;
        View.MouseLeftButtonUp += OnUp;
        View.LostMouseCapture += (_, _) => Drop();
        // Its real size is known only once it is laid out.
        Bubble.SizeChanged += (_, _) => PlaceBubble();
        Bubble.MouseEnter += (_, _) => OnOver(true);
        Bubble.MouseLeave += (_, _) => OnOver(false);

        stage.SizeChanged += (_, _) =>
        {
            (_confetti.Width, _confetti.Height) = (stage.ActualWidth, stage.ActualHeight);
            OnLayout();
        };
        stage.LayoutUpdated += (_, _) => OnLayout();
        stage.Loaded += (_, _) =>
        {
            if (Window.GetWindow(stage) is { } window)
            {
                window.PreviewKeyDown += OnKey;
            }
        };
        model.PropertyChanged += OnModel;
        parts.Activity.Changed += OnActivity;
        parts.Look.Changed += OnActivity;
        AttachTrips();
        AttachPastimes();
        AttachRest();
        parts.Activity.GameStarted += () => Tell(CoreyNews.GameStarted);
        parts.Activity.GameEnded += () => Tell(CoreyNews.GameEnded);
        if (parts.Streak is Streak streak)
        {
            streak.News += Tell;
            parts.Activity.GameStarted += streak.GameStarted;
            streak.Check();
        }

        AttachExtras();
        Clock.Add(_confetti);
        Clock.Add(this);
        OnActivity();
    }

    public void Tell(CoreyNews news, string detail = "")
    {
        if (news is CoreyNews.Updating or CoreyNews.UpdateDone)
        {
            _updating = news == CoreyNews.Updating;
        }

        if (!_parts.Look.Current.Corey)
        {
            return;
        }

        EndPeek();
        if (news == CoreyNews.GameStarted && Depart())
        {
            return;
        }

        if (news == CoreyNews.StreakGrew && _trip == Trip.Comes)
        {
            // The bus waits until it is read.
            SayStreak(detail);
            _busWaits = Now + StreakStays;
            return;
        }

        // Good news from while nobody looked is told when somebody does.
        if (_trip != Trip.None || !_parts.Activity.Awake || !Shown || _held > 0 || Partying || _moving is Moving.Air or Moving.Carried || (Bubble.Asks && news is not (CoreyNews.GameStarted or CoreyNews.Problem)))
        {
            if (news is not (CoreyNews.GameStarted or CoreyNews.Updating))
            {
                _waiting.RemoveAll(waiting => waiting.News == news && news != CoreyNews.OutfitUnlocked);
                _waiting.Add((news, detail));
            }

            return;
        }

        switch (news)
        {
            case CoreyNews.ServerReady:
                Do("cheer", 1980);
                break;
            case CoreyNews.Updating:
                Do("build", 6990);
                break;
            case CoreyNews.UpdateDone:
                Do("cheer", 1980);
                break;
            case CoreyNews.Failed:
                Do("worried", 5940);
                Say("Want help with that?", "Yes please", AskForHelp);
                break;
            case CoreyNews.Problem when _parts.Problems.Take() is { } problem:
                Do("wave", 1200);
                Say(problem.Say, problem.Button, () => _model.Answer(problem), "Not now");
                break;
            case CoreyNews.GameStarted when !MayMove:
                Leave();
                break;
            case CoreyNews.GameStarted:
                Do("wave", 1200);
                _wavesOff = true;
                break;
            case CoreyNews.StreakGrew:
                Do("cheer", 2640);
                SayStreak(detail);
                break;
            case CoreyNews.StreakLost:
                Do("wave", 1200);
                Say($"That was a good {detail} day streak. Next one starts with your next game!");
                break;
            case CoreyNews.GameEnded when _match is { } match:
                _match = null;
                SayAfterMatch(match);
                break;
            case CoreyNews.OutfitUnlocked:
                Throw(40);
                Do("cheer", 3300);
                SayUnlocked(detail);
                break;
        }
    }

    private void SayStreak(string days) => Say(days == "1" ? "Day 1 of a new streak!" : $"{days} days in a row!");

    public void Say(string text, string? button = null, Action? action = null) => Say(text, button, action, null);

    /// <param name="no">A second button that only closes it.</param>
    private void Say(string text, string? button, Action? action, string? no)
    {
        if (!Shown)
        {
            return;
        }

        StopPastime();
        Look();
        Bubble.Show(text, button, action, no);
        PlaceBubble();
        (_bubbleIsHover, _bubbleIsLoad) = (false, false);
        _bubbleUntil = Now + (no is not null ? QuestionStays : BubbleStays + (button is null ? 0 : 5000));
        Clock.Update();
    }

    /// <summary>Wears these pieces from corey.json and does <paramref name="idle"/> now and then.</summary>
    public void Wear(IReadOnlyList<string> pieces, string idle = "idle")
    {
        if (!pieces.SequenceEqual(View.Pieces))
        {
            View.Wear(pieces, Now);
        }

        LookIdle = idle;
        Clock.Update();
    }

    /// <summary>He stops deciding for himself until it is disposed (the tour, the intro).</summary>
    public IDisposable Hold()
    {
        ++_held;
        EndTrip();
        StopPastime();
        StopParty();
        _afterWalk = null;
        return new Holding(this);
    }

    /// <summary>Does one thing now, where he is; 0 ms = the animation once.</summary>
    public void Do(string animation, double ms = 0)
    {
        if (_moving is Moving.Air or Moving.Carried)
        {
            return;
        }

        _moving = Moving.No;
        _afterWalk = null;
        View.Play(animation, Now, again: true);
        _until = Now + (ms > 0 ? ms : CoreySheet.Shared.Anims[animation].Length);
        Clock.Update();
    }

    /// <summary>Jumps to a place on the stage; <paramref name="then"/> when he stands there.</summary>
    public void GoTo(Point foot, Action? then = null)
    {
        _ledge = null;
        if (!Animate)
        {
            Stand(foot);
            then?.Invoke();
            return;
        }

        Jump(foot, then);
    }

    /// <summary>To the free place on this page nearest to a point.</summary>
    public void GoNear(Point at, Action? then = null)
    {
        Look();
        if (CoreyPlaces.Nearest(_ledges, at) is { } ledge)
        {
            GoTo(new Point(ledge.Clamp(at.X), ledge.Y), then);
            _ledge = ledge;
        }
        else
        {
            then?.Invoke();
        }
    }

    /// <summary>Confetti from where he is.</summary>
    public void Throw(int count)
    {
        if (Animate)
        {
            _confetti.Burst(new Point(View.Foot.X, View.Foot.Y - 50), count, Now);
            Clock.Update();
        }
    }

    public double Update(double now)
    {
        if (!Shown)
        {
            return double.PositiveInfinity;
        }

        if (now >= _bubbleUntil)
        {
            CloseBubble();
        }

        var told = _trip == Trip.None ? TellLoading(now) : double.PositiveInfinity;
        var due = Math.Min(_bubbleUntil, told);
        if (_trip == Trip.Away)
        {
            return double.PositiveInfinity;
        }

        if (Leaving)
        {
            due = Math.Min(due, UpdateTrip(now));
            due = Math.Min(due, View.Update(now));
            // Waiting may take minutes: four pictures a second, whatever he wears.
            return _trip == Trip.Waits ? Math.Max(due, now + 240) : due;
        }

        if (!Animate)
        {
            return Math.Min(due, UpdateStill(now));
        }

        if (_party.On)
        {
            due = Math.Min(due, UpdateParty(now));
        }

        due = Math.Min(due, _moving switch
        {
            Moving.Walk => UpdateWalk(now),
            Moving.Air => UpdateAir(now),
            Moving.Peeks => UpdatePeek(now),
            Moving.Carried => UpdateCarried(now),
            _ => double.PositiveInfinity,
        });
        if (_moving == Moving.No && !_party.On && _held == 0)
        {
            if (_stale && now - _lookedAt > 500)
            {
                CheckPlace();
            }
            else if (_stale)
            {
                due = Math.Min(due, _lookedAt + 501);
            }

            if (_moving == Moving.No && _called > now - 3000)
            {
                _called = double.NegativeInfinity;
                if (Depart())
                {
                    return now;
                }
            }

            if (_wavesOff && now >= _until)
            {
                Leave();
                return double.PositiveInfinity;
            }

            ShowLoading();
            if (Leaving)
            {
                return now;
            }

            if (now >= _until && _moving == Moving.No)
            {
                Decide(now);
            }

            if (_moving != Moving.No)
            {
                return now;
            }

            due = Math.Min(due, View.Opacity > 0 ? _until : double.PositiveInfinity);
        }

        return Math.Min(due, View.Update(now));
    }

    /// <summary>Animations are off: he stands on the page and changes only when something happens. No timer runs for that.</summary>
    private double UpdateStill(double now)
    {
        if ((_ledge is null || _stale) && _held == 0 && _moving != Moving.Carried)
        {
            if (_ledge is not null && now - _lookedAt <= 500)
            {
                return _lookedAt + 501;
            }

            // The page may have changed under him: a list that came in, a smaller window.
            Look();
            if (_ledge is null && (_ledges.Count > 0 || View.Opacity > 0))
            {
                Appear();
            }
        }

        if (_ledge is null && _stale && _held == 0)
        {
            return now + 500;
        }

        // What waited is told here too, one after the other. Whatever ends one of these reasons comes back here by itself.
        if (now >= _until && _waiting.Count > 0 && View.Opacity > 0 && !Bubble.Showing && _held == 0 && _trip == Trip.None && _moving == Moving.No && _parts.Activity is { Awake: true, Covered: false })
        {
            TellNext();
            return now;
        }

        if (now >= _until)
        {
            View.Play("idle", now);
            return double.PositiveInfinity;
        }

        return View.Animation == "idle" ? double.PositiveInfinity : _until;
    }

    private void Decide(double now)
    {
        if (_over || Bubble.Showing)
        {
            // Somebody is with him: he stays, on his feet.
            _sitting.GetUp(now);
            View.Play(Standing(), now);
            _until = now + 1000;
            return;
        }

        Look();
        if (_ledge is null)
        {
            if (_ledges.Count > 0 || View.Opacity > 0)
            {
                Appear();
            }

            return;
        }

        if (_waiting.Count > 0)
        {
            TellNext();
            return;
        }

        if (View.Animation == "bush")
        {
            // Nobody came: then he comes out himself.
            Startle();
            return;
        }

        var seats = CoreyPlaces.Seats(_ledge, _taken, View.Unit);
        if (Rest(now, seats) || PassTime(now))
        {
            return;
        }

        _music = _heard ?? _parts.Music.Playing;
        var x = View.Foot.X;
        var doing = _mind.Next(new Around(_ledge.Width, x - _ledge.Left > 24 && _ledge.Right - x > 34 && HasHeadroom(),
            _ledges.Count(ledge => ledge.Width > 30) > 1, CoreyMind.IsNight(_time.GetLocalNow().DateTime), _updating, LookIdle, _music,
            CoreyMind.IsNight(_time.GetLocalNow().DateTime) ? Pastimes.Place(Pastimes.Campfire, _ledge, x, View.Unit, _taken) : null));
        if (doing.At is { } place)
        {
            Begin(doing.Animation, place);
        }
        else if (doing.Walk)
        {
            _afterWalk = doing;
            WalkTo(_ledge.Left + _random.NextDouble() * _ledge.Width);
        }
        else if (doing.Hop && _ledges.Where(ledge => ledge != _ledge && ledge.Width > 30).ToArray() is { Length: > 0 } others)
        {
            var next = others[_random.Next(others.Length)];
            Jump(new Point(next.Clamp(View.Foot.X + (_random.NextDouble() - 0.5) * 200), next.Y), null);
            _ledge = next;
        }
        else
        {
            View.Play(doing.Animation == "idle" ? Standing() : doing.Animation, now);
            _until = now + (doing.Ms > 0 ? doing.Ms : CoreySheet.Shared.Anims[doing.Animation].Length);
        }
    }

    private void TellNext()
    {
        var (news, detail) = _waiting[0];
        _waiting.RemoveAt(0);
        Tell(news, detail);
    }

    /// <summary>The treadmill's belt lifts him: free above him too?</summary>
    private bool HasHeadroom()
    {
        var above = View.Body;
        above = new Rect(above.Left - 6 * View.Unit, above.Top - 7 * View.Unit, above.Width + 12 * View.Unit, 7 * View.Unit);
        return !_taken.Any(above.IntersectsWith);
    }

    // ---- Places

    private void Look()
    {
        if (!_stale)
        {
            return;
        }

        _lookedAt = Now;
        if (_stage.ActualWidth <= 0)
        {
            // Not laid out yet.
            return;
        }

        _root ??= (Visual?)VisualTreeHelper.GetParent(_stage) ?? _stage;
        (_ledges, _taken, _flown) = CoreyPlaces.Look(_root, _stage, View.Unit);
        _stale = false;
        if (_ledge is not null)
        {
            // The same edge as it is now: it may have got shorter, or have gone.
            _ledge = _ledges.FirstOrDefault(ledge => ledge.Element == _ledge.Element && ledge.Name == _ledge.Name && Math.Abs(ledge.Y - View.Foot.Y) < 2 &&
                View.Foot.X >= ledge.Left - 1 && View.Foot.X <= ledge.Right + 1);
        }
    }

    /// <summary>Something on the page moved. Cheap: only the edge under him is measured here, the page itself when he next thinks.</summary>
    private void OnLayout()
    {
        if (!_stale)
        {
            _stale = true;
            if (Shown && _held == 0 && (_ledge is null || !Animate) && _moving == Moving.No)
            {
                Clock.Update();
            }
        }

        if (!Shown || _held > 0 || _moving is Moving.Carried or Moving.Air || _ledge is null)
        {
            return;
        }

        var y = _ledge.Element is { } element ? CoreyPlaces.Edge(element, _stage)?.Y : _stage.ActualHeight;
        if (y is not { } edge)
        {
            Appear();
        }
        else if (Math.Abs(edge - View.Foot.Y) > 0.5)
        {
            _ledge = _ledge with { Y = edge };
            Place(View.Foot with { Y = edge });
            PlaceBubble();
        }
    }

    private void CheckPlace()
    {
        Look();
        // The page is another now: there may be room for the bus.
        (_loadShown, _loadMoved) = (false, false);
        if (_ledge is null)
        {
            Appear();
        }
    }

    /// <summary>Comes onto the page: drops the last bit onto one of its places. Gone while it has none.</summary>
    private void Appear()
    {
        if (_trip != Trip.None)
        {
            return;
        }

        CloseBubble();
        _stale = true;
        Look();
        // The page's own places first; the window's edge is for a page without.
        var roomy = _ledges.Where(ledge => ledge.Width >= 0 && ledge.Name != CoreyPlaces.Floor).ToArray();
        roomy = roomy.Length > 0 ? roomy : [.. _ledges];
        if (roomy.Length == 0)
        {
            (_ledge, _moving) = (null, Moving.No);
            View.Opacity = 0;
            View.IsHitTestVisible = false;
            Moved?.Invoke();
            return;
        }

        var ledge = roomy[_random.Next(roomy.Length)];
        var foot = new Point(ledge.Left + _random.NextDouble() * ledge.Width, ledge.Y);
        View.Opacity = 1;
        View.IsHitTestVisible = true;
        if (Animate && GlideTo(foot, ledge))
        {
            // He is on his way down.
        }
        else if (Animate)
        {
            Stand(foot with { Y = foot.Y - 44 });
            FallTo(foot, null, wave: false);
        }
        else
        {
            Stand(foot);
        }

        _ledge = ledge;
    }

    private void Stand(Point foot)
    {
        _moving = Moving.No;
        (_toss, _landing) = (null, null);
        Place(foot);
        View.Play("idle", Now);
        _until = Now + 1500;
    }

    private void Place(Point foot)
    {
        View.MoveTo(foot);
        Moved?.Invoke();
    }

    // ---- Moving

    private void WalkTo(double x)
    {
        (_from, _to, _since) = (View.Foot, View.Foot with { X = x }, Now);
        _moving = Moving.Walk;
        View.Play(x < _from.X ? "walk_left" : "walk", Now);
    }

    private double UpdateWalk(double now)
    {
        if (_over || Bubble.Showing)
        {
            _moving = Moving.No;
            View.Play(Standing(), now);
            _until = now + 1000;
            return _until;
        }

        if (_stale && now - _lookedAt > 500)
        {
            // The page or the window changed on his way.
            Look();
            if (_ledge is null || _to.X < _ledge.Left - 1 || _to.X > _ledge.Right + 1)
            {
                (_moving, _afterWalk, _until) = (Moving.No, null, now + 1000);
                View.Play("idle", now);
                if (_ledge is null)
                {
                    Appear();
                }

                return now;
            }
        }

        var steps = Math.Floor((now - _since) / WalkStep + 0.01);
        var way = _to.X - _from.X;
        var gone = steps * View.Unit;
        if (gone >= Math.Abs(way))
        {
            _moving = Moving.No;
            Place(View.Foot with { X = _to.X });
            View.Play(_afterWalk is { Animation: not "idle" } doing ? doing.Animation : Standing(), now);
            _until = now + (_afterWalk?.Ms ?? 1500);
            _afterWalk = null;
            return _until;
        }

        Place(View.Foot with { X = _from.X + Math.Sign(way) * gone });
        return _since + (steps + 1) * WalkStep;
    }

    /// <summary>Crouch, then an arc to another place.</summary>
    private void Jump(Point to, Action? then)
    {
        var way = to - View.Foot;
        (_from, _to, _then) = (View.Foot, to, then);
        View.Play("jump", Now, again: true);
        // He leaves the ground when the crouch is over.
        _since = Now + CoreySheet.Shared.Anims["jump"].Frames[0].Ms;
        _takes = Math.Clamp(380 + way.Length * 0.55, 420, 900);
        (_glides, _toss, _landing) = (false, null, null);
        _arc = 46 + Math.Max(0, -way.Y) * 0.12;
        _moving = Moving.Air;
        View.IsHitTestVisible = false;
        CloseBubble();
        Clock.Update();
    }

    private void FallTo(Point to, Action? then, bool wave)
    {
        (_from, _to, _then, _since) = (View.Foot, to, then, Now);
        _takes = Math.Max(130, Math.Sqrt(2 * Math.Max(0, to.Y - _from.Y) / Fall) * 1000);
        _arc = 0;
        _waveAfter = wave;
        _moving = Moving.Air;
        View.IsHitTestVisible = false;
        (_glides, _toss, _landing) = (false, null, null);
        View.Play("fall", Now);
        Clock.Update();
    }

    private bool _waveAfter;

    private double UpdateAir(double now)
    {
        if (_toss is { } toss)
        {
            return UpdateToss(toss, now);
        }

        var part = Math.Clamp((now - _since) / _takes, 0, 1);
        if (now < _since)
        {
            return _since;
        }

        if (part < 1)
        {
            var y = _arc > 0 ? _from.Y + (_to.Y - _from.Y) * part - 4 * _arc * part * (1 - part) : _from.Y + (_to.Y - _from.Y) * part * part;
            Place(_glides ? Gliding(part) : new Point(_from.X + (_to.X - _from.X) * part, y));
            return now + 16;
        }

        _moving = Moving.No;
        Place(_to);
        View.IsHitTestVisible = true;
        if (_landing is { } reaction)
        {
            _landing = null;
            React(reaction, now);
        }
        else
        {
            View.Play("land", now, again: true);
            _until = now + CoreySheet.Shared.Anims["land"].Length + (_waveAfter ? CoreySheet.Shared.Anims["wave"].Length : 0);
        }

        (_waveAfter, _glides) = (false, false);
        _stale = true;
        var then = _then;
        _then = null;
        then?.Invoke();
        return now;
    }

    // ---- Party

    internal void ClickForPicture() => OnClick();

    internal void LetGoForPicture(Point foot)
    {
        _moving = Moving.Carried;
        View.Play("carried", Now, again: true);
        Place(foot);
        Drop();
    }

    internal bool SitForPicture()
    {
        _stale = true;
        Look();
        if (_ledges.SelectMany(ledge => CoreyPlaces.Seats(ledge, _taken, View.Unit)).FirstOrDefault() is not { } seat)
        {
            return false;
        }

        _moving = Moving.No;
        Place(new Point((seat.Left + seat.Right) / 2, seat.Y));
        _ledge = _ledges.First(ledge => ledge.Y == seat.Y);
        Do("sit_swing", 5760);
        return true;
    }

    /// <summary>Where he can stand and sit now, as text for the check behind the pictures.</summary>
    internal string PlacesNow()
    {
        _stale = true;
        Look();
        return string.Join("  ", _ledges.Select(ledge => $"{ledge.Name} y{ledge.Y:0} {ledge.Left:0}-{ledge.Right:0} sit {string.Join(",", CoreyPlaces.Seats(ledge, _taken, View.Unit).Select(seat => $"{seat.Left:0}-{seat.Right:0}"))}"));
    }

    /// <summary>For still pictures: what his clock does half a second after the page changed.</summary>
    internal void LookAgain()
    {
        if (Shown && !Animate && _held == 0 && _moving == Moving.No)
        {
            _stale = true;
            CheckPlace();
        }
    }

    /// <summary>What he stands in front of right now that matters; for the check behind the pictures.</summary>
    internal Rect? Covers()
    {
        _stale = true;
        Look();
        // Touching isn't covering.
        var body = Rect.Inflate(View.Body, -1, -1);
        return View.Opacity > 0 ? _taken.Where(body.IntersectsWith).Select(box => (Rect?)box).FirstOrDefault() : null;
    }

    private void OnClick()
    {
        if (_party.Click(Now, out var secret))
        {
            StartParty(secret);
        }
        else
        {
            Throw(6);
        }
    }

    private void StartParty(bool secret)
    {
        CloseBubble();
        _moving = Moving.No;
        _afterWalk = null;
        _nextBurst = Now;
        _parts.Music.Party();
        if (secret)
        {
            FoundSecret();
        }

        if (!Animate)
        {
            // No dance and no paper when nothing may move: he is just happy.
            _party.Stop();
            View.Play("cheer", Now, again: true);
            _until = Now + 6000;
            Say("Party!");
            return;
        }

        View.Play(_party.Dance(Now), Now, again: true);
        Clock.Update();
    }

    private double UpdateParty(double now)
    {
        if (_party.IsOver(now))
        {
            _party.Stop();
            View.Play("cheer", now, again: true);
            _until = now + 1320;
            _stale = true;
            return now;
        }

        if (now >= _nextBurst)
        {
            var left = _party.Ends - now;
            _confetti.Burst(new Point(View.Foot.X, View.Foot.Y - 50), left > CoreyParty.Length - 100 || _party.Secret ? 60 : 16, now);
            // Nothing new in the last seconds, so the air is clear when the song ends.
            _nextBurst = left < 3500 ? double.PositiveInfinity : now + CoreyParty.Beat * 2;
        }

        if (_moving == Moving.No)
        {
            View.Play(_party.Dance(now + 1), now);
        }

        return Math.Min(_nextBurst, _party.NextDance(now + 1));
    }

    private void StopParty()
    {
        if (_party.On)
        {
            _party.Stop();
            _until = Now;
        }

        _confetti.Clear();
    }

    private void FoundSecret()
    {
        // His party hat is what the secret gives.
        if (!_parts.Look.Current.Unlocked.Contains("birthday"))
        {
            _parts.Look.Change(look => look.Unlocked.Add("birthday"));
            _waiting.Add((CoreyNews.OutfitUnlocked, "birthday"));
        }
    }

    private static readonly Key[] Code = [Key.Up, Key.Up, Key.Down, Key.Down, Key.Left, Key.Right, Key.Left, Key.Right, Key.B, Key.A];

    /// <summary>The old code, typed anywhere but into a field, finds the hidden dance too.</summary>
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase or PasswordBox)
        {
            _konami = 0;
            return;
        }

        _konami = e.Key == Code[_konami] ? _konami + 1 : e.Key == Code[0] ? 1 : 0;
        if (_konami == Code.Length)
        {
            _konami = 0;
            if (Shown && _held == 0 && _parts.Activity.Awake && _moving is Moving.No or Moving.Walk && _trip == Trip.None)
            {
                _party.StartSecret(Now);
                StartParty(true);
            }
        }
    }

    // ---- Mouse

    private void OnOver(bool over)
    {
        _over = over || View.IsMouseOver || Bubble.IsMouseOver;
        if (_over)
        {
            if (Bubble.Showing)
            {
                _bubbleUntil = double.PositiveInfinity;
            }
            else if (Startle())
            {
                // Out of the bush first; then he may be asked.
            }
            else if (!Partying && !Reacting && _moving is Moving.No or Moving.Walk && _held == 0 && _model.CurrentPage != LauncherPage.Corey)
            {
                Say(Greetings[_random.Next(Greetings.Length)], null, AskForHelp);
                (_bubbleIsHover, _bubbleUntil) = (true, double.PositiveInfinity);
            }
        }
        else if (Bubble.Showing)
        {
            // Long enough to get from him to the bubble.
            _bubbleUntil = Now + (_bubbleIsHover ? BubbleAfterHover : Bubble.Asks ? QuestionStays : BubbleStays);
        }

        Clock.Update();
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = e.GetPosition(_stage);
        View.CaptureMouse();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } pressed)
        {
            return;
        }

        var at = e.GetPosition(_stage);
        if (_moving != Moving.Carried)
        {
            if ((at - pressed).Length < DragFrom || _held > 0 || !Animate)
            {
                return;
            }

            StopParty();
            CloseBubble();
            _moving = Moving.Carried;
            _ledge = null;
            _hand.Clear();
            _shakenAside.Forget();
            _shakenUp.Forget();
            View.Play("carried", Now, again: true);
            Clock.Update();
        }

        // By the top of his head.
        Hand(at);
        Shake(at);
        Place(new Point(Math.Clamp(at.X, 20, Math.Max(20, _stage.ActualWidth - 20)), Math.Clamp(at.Y + 20 * View.Unit, 24 * View.Unit, Math.Max(24 * View.Unit, _stage.ActualHeight))));
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        var clicked = _pressed is not null && _moving != Moving.Carried;
        _pressed = null;
        View.ReleaseMouseCapture();
        if (clicked && _held == 0)
        {
            OnClick();
        }

        e.Handled = true;
    }

    /// <summary>Let go: he falls on the edge below, or the nearest one, and takes it by the height.</summary>
    private void Drop()
    {
        _pressed = null;
        if (_moving != Moving.Carried)
        {
            return;
        }

        _moving = Moving.No;
        _stale = true;
        Look();
        if (TossIt())
        {
            return;
        }

        if (CoreyPlaces.Nearest(_ledges, View.Foot) is not { } ledge)
        {
            Appear();
            return;
        }

        var to = new Point(ledge.Clamp(View.Foot.X), ledge.Y);
        if (to.Y >= View.Foot.Y - 4)
        {
            var reaction = Drops.Reaction(to.Y - View.Foot.Y, thrown: false);
            FallTo(to, null, wave: false);
            _landing = reaction;
        }
        else
        {
            Jump(to, null);
            _landing = Drops.Reaction(0, thrown: false);
        }

        _ledge = ledge;
    }

    private void AskForHelp()
    {
        CloseBubble();
        _model.CurrentPage = LauncherPage.Corey;
    }

    private void CloseBubble()
    {
        Bubble.Hide();
        _bubbleIsLoad = false;
        _bubbleUntil = double.PositiveInfinity;
    }

    private void PlaceBubble()
    {
        if (!Bubble.Showing)
        {
            return;
        }

        // Aboard, above the whole bus.
        var body = _trip is not (Trip.Lifts or Trip.Waits) ? View.Body
            : new Rect(_way.Out.From.X - Flights.BusHalf * View.Unit, _way.Out.From.Y - Flights.BusTall * View.Unit, Flights.BusHalf * 2 * View.Unit, Flights.BusTall * View.Unit);
        var hat = View.Pieces.Any(piece => CoreySheet.Shared.Pieces.TryGetValue(piece, out var it) && it.Slot == "head") ? 12 * View.Unit : View.Unit;
        Bubble.PlaceAt(CoreyBubble.Place(Bubble.ActualHeight > 0 ? Bubble.RenderSize : Bubble.DesiredSize, body, hat, new Size(_stage.ActualWidth, _stage.ActualHeight), _taken), body);
    }

    // ---- The launcher around him

    private void OnModel(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.CurrentPage):
                CloseBubble();
                _stale = true;
                _ledge = null;
                if (_held == 0 && Shown && _moving != Moving.Carried)
                {
                    // After the new page is laid out.
                    View.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
                    {
                        if (_trip is Trip.Comes or Trip.Hops or Trip.Lifts or Trip.Waits)
                        {
                            WaitElsewhere();
                            return;
                        }

                        if (_held == 0 && Shown && _ledge is null && _moving != Moving.Carried)
                        {
                            // There may be room for the bus here.
                            (_loadShown, _loadMoved) = (false, false);
                            var dancing = Partying;
                            Appear();
                            if (dancing && !Animate)
                            {
                                _party.Stop();
                            }
                        }
                    });
                }

                break;
            case nameof(MainViewModel.Message) when _model.Message.Length > 0 && _parts.Problems.Pending is null:
                Tell(CoreyNews.Failed);
                break;
            case nameof(MainViewModel.AssetsVisible):
                Tell(_model.AssetsVisible ? CoreyNews.Updating : CoreyNews.UpdateDone);
                break;
        }
    }

    /// <summary>Awake, animations or his switch changed: everything stops or goes on from here.</summary>
    private void OnActivity()
    {
        OnActivityTrip();
        var on = _parts.Look.Current.Corey || _held > 0;
        var awake = _parts.Activity.Awake;
        if (on != Shown)
        {
            View.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            (_ledge, _stale, _moving, _until) = (null, true, Moving.No, 0);
            _toss = null;
            if (!on)
            {
                EndTrip();
                StopParty();
                CloseBubble();
                Moved?.Invoke();
            }
        }

        if (!awake || !Animate)
        {
            StopParty();
        }

        if (!Animate && on && _trip == Trip.None)
        {
            Freeze();
        }

        Clock.Running = on && (awake || (Leaving && !_parts.Activity.Minimized));
        ShowLoading();
        Clock.Update();
    }

    /// <summary>Nothing may move: he just stands somewhere on the page, with no timer behind him.</summary>
    private void Freeze()
    {
        if (_moving == Moving.Peeks)
        {
            (_moving, _ledge) = (Moving.No, null);
        }
        else if (_moving != Moving.No)
        {
            _moving = Moving.No;
            Place(_to);
            View.IsHitTestVisible = true;
            // Thrown out of his places: he appears on one.
            (_toss, _glides) = (null, false);
        }

        View.Play("idle", Now, again: true);
    }

    private sealed class Holding(LiveCorey corey) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (!_done)
            {
                _done = true;
                --corey._held;
                corey._until = 0;
                corey._stale = true;
                corey._ledge = null;
                corey.OnActivity();
                corey.Clock.Update();
            }
        }
    }
}
