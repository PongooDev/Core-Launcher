using System.Windows.Controls;

namespace Core.Launcher;

/// <summary>What Corey reacts to. Pages and the view model only report; what he does about it is his own business.</summary>
public enum CoreyNews
{
    ServerReady,
    Updating,
    UpdateDone,

    /// <summary>Something failed and a message is on screen: his bubble offers help with it.</summary>
    Failed,
    GameStarted,
    GameEnded,
    StreakGrew,
    StreakLost,
    OutfitUnlocked,
}

public interface ICorey
{
    /// <summary>
    /// Gives him the layer over the pages. Its background stays null, so clicks beside him reach what is below. He finds
    /// his places from the <see cref="Spot"/>s of whatever is showing.
    /// </summary>
    void Attach(Canvas stage, LauncherParts parts, MainViewModel model);

    void Tell(CoreyNews news, string detail = "");

    /// <summary>Shows a bubble next to him; <paramref name="button"/> runs <paramref name="action"/>.</summary>
    void Say(string text, string? button = null, Action? action = null);

    /// <summary>The short tour of the launcher.</summary>
    void StartTour();

    /// <summary>The first start's intro again (Settings, About).</summary>
    void PlayIntro();
}

/// <summary>Stand-in: he isn't there yet.</summary>
public sealed class StillCorey : ICorey
{
    public void Attach(Canvas stage, LauncherParts parts, MainViewModel model)
    {
    }

    public void Tell(CoreyNews news, string detail = "")
    {
    }

    public void Say(string text, string? button = null, Action? action = null)
    {
    }

    public void StartTour()
    {
    }

    public void PlayIntro()
    {
    }
}
