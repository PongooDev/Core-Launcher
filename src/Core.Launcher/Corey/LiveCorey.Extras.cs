namespace Core.Launcher;

/// <summary>The tour, the intro, the wardrobe, the pet and the lines after a match hook in here.</summary>
public sealed partial class LiveCorey
{
    public void StartTour()
    {
    }

    public void PlayIntro()
    {
    }

    /// <summary>Called once from Attach, before the clock starts.</summary>
    private void AttachExtras()
    {
    }

    private void SayUnlocked(string gift)
    {
        if (CoreySheet.Shared.Looks.TryGetValue(gift, out var look))
        {
            Say($"New outfit: {look.Name}!");
        }
    }
}
