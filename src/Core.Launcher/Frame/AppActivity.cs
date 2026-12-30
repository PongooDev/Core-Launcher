using System.Windows;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// The one place that knows whether the launcher is being looked at. Everything that moves or plays asks here and
/// listens to <see cref="Changed"/>: it stops its timers when <see cref="Awake"/> or <see cref="Animate"/> turns false,
/// instead of running on unseen.
/// </summary>
public sealed class AppActivity
{
    private readonly LookStore _look;
    private (bool Awake, bool Animate, bool Focused, bool GameLoading, bool GameRunning) _announced;

    public AppActivity(LookStore look)
    {
        _look = look;
        _announced = State;
        look.Changed += Announce;
        SystemParameters.StaticPropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
            {
                Announce();
            }
        };
    }

    /// <summary>The launcher's window has the focus.</summary>
    public bool Focused { get; private set; }

    public bool Minimized { get; private set; }

    /// <summary>The update's notice lies over everything (<see cref="UpdateCover"/>): what moves behind it stops.</summary>
    public bool Covered { get; private set; }

    /// <summary>A game was started here and has no window yet (<see cref="GameWindows"/>). The player is still at the launcher.</summary>
    public bool GameLoading { get; private set; }

    /// <summary>A game started here is running, its window is there.</summary>
    public bool GameRunning { get; private set; }

    /// <summary>Somebody can be looking: not minimized, and during a game only while the player is back on the launcher.</summary>
    public bool Awake => !Minimized && (!GameRunning || Focused);

    /// <summary>Things may move: awake, not covered, on in Settings, and Windows' own "animation effects" is on.</summary>
    public bool Animate => Awake && !Covered && _look.Current.Animations && SystemParameters.ClientAreaAnimation;

    /// <summary>Any of the above changed.</summary>
    public event Action? Changed;

    /// <summary>The game's window came up. A start that fails before that never raises this, nor <see cref="GameEnded"/>.</summary>
    public event Action? GameStarted;

    public event Action? GameEnded;

    private (bool, bool, bool, bool, bool) State => (Awake, Animate, Focused, GameLoading, GameRunning);

    public void SetFocused(bool focused)
    {
        Focused = focused;
        Announce();
    }

    public void SetMinimized(bool minimized)
    {
        Minimized = minimized;
        Announce();
    }

    public void SetCovered(bool covered)
    {
        Covered = covered;
        Announce();
    }

    public void SetGame(bool loading, bool running)
    {
        var was = GameRunning;
        (GameLoading, GameRunning) = (loading && !running, running);
        Announce();
        if (running != was)
        {
            (running ? GameStarted : GameEnded)?.Invoke();
        }
    }

    public void SetGameRunning(bool running) => SetGame(false, running);

    private void Announce()
    {
        if (State != _announced)
        {
            _announced = State;
            Changed?.Invoke();
        }
    }
}
