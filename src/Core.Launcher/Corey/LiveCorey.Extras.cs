using System.Windows;

namespace Core.Launcher;

/// <summary>The tour, the intro, the wardrobe, the pet and the lines after a match hook in here.</summary>
public sealed partial class LiveCorey
{
    private IDisposable? _welcoming;

    public void StartTour() => _parts.Welcome.StartTour();

    public void PlayIntro() => _parts.Welcome.PlayIntro();

    /// <summary>Called once from Attach, before the clock starts.</summary>
    private void AttachExtras() => _parts.Welcome.Flow.Changed += OnWelcome;

    /// <summary>The intro, the question and the tour draw him themselves: until they are over he waits, then he is where they left him.</summary>
    private void OnWelcome()
    {
        if (_parts.Welcome.Flow.Step != WelcomeStep.Nothing)
        {
            CloseBubble();
            _welcoming ??= Hold();
        }
        else if (_welcoming is { } holding)
        {
            _welcoming = null;
            holding.Dispose();
            if (_parts.Welcome.Feet is { } feet)
            {
                StandNear(feet);
            }
        }
    }

    private void StandNear(Point at)
    {
        _stale = true;
        Look();
        if (Shown && CoreyPlaces.Nearest(_ledges, at) is { } ledge)
        {
            View.Opacity = 1;
            View.IsHitTestVisible = true;
            Stand(new Point(ledge.Clamp(at.X), ledge.Y));
            _ledge = ledge;
        }
    }

    private void SayUnlocked(string gift)
    {
        if (CoreySheet.Shared.Looks.TryGetValue(gift, out var look))
        {
            Say($"New outfit: {look.Name}!");
        }
    }
}
