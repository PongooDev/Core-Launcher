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
    private (bool Awake, bool Animate, bool Focused, bool GameRunning) _announced;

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

    /// <summary>A game client started here is running.</summary>
    public bool GameRunning { get; private set; }

    /// <summary>Somebody can be looking: not minimized, and during a game only while the player is back on the launcher.</summary>
    public bool Awake => !Minimized && (!GameRunning || Focused);

    /// <summary>Things may move: awake, on in Settings, and Windows' own "animation effects" is on.</summary>
    public bool Animate => Awake && _look.Current.Animations && SystemParameters.ClientAreaAnimation;

    /// <summary>Any of the above changed.</summary>
    public event Action? Changed;

    public event Action? GameStarted;

    public event Action? GameEnded;

    private (bool, bool, bool, bool) State => (Awake, Animate, Focused, GameRunning);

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

    public void SetGameRunning(bool running)
    {
        if (running == GameRunning)
        {
            return;
        }

        GameRunning = running;
        Announce();
        (running ? GameStarted : GameEnded)?.Invoke();
    }

    private void Announce()
    {
        if (State != _announced)
        {
            _announced = State;
            Changed?.Invoke();
        }
    }
}
