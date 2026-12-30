using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>Days in a row a game was started here.</summary>
public interface IStreak
{
    /// <summary>The streak as of today: 0 once a day was missed.</summary>
    int Days { get; }

    int Best { get; }

    /// <summary>A game was started today.</summary>
    bool Today { get; }

    /// <summary>A game client really started; the only thing that counts.</summary>
    void GameStarted();

    event Action? Changed;
}

/// <summary>Stand-in: shows what is saved and counts nothing.</summary>
public sealed class StillStreak(LookStore look) : IStreak
{
    public int Days => look.Current.StreakDays;

    public int Best => look.Current.BestStreak;

    public bool Today => look.Current.StreakDay == DateOnly.FromDateTime(DateTime.Now);

    public void GameStarted() => Changed?.Invoke();

    public event Action? Changed;
}
