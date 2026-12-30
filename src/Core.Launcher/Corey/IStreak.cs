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
