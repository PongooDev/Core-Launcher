using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

public enum WelcomeStep
{
    Nothing,
    Intro,
    Question,
    Tour,
}

/// <summary>
/// The order of the first start: intro, then "Want a quick tour?", then the tour. The intro and the question come once in
/// the launcher's life; look.json remembers both. No window in here, so the rules can be tested.
/// </summary>
public sealed class WelcomeFlow(LookStore look, int steps)
{
    public WelcomeStep Step { get; private set; }

    /// <summary>The tour's step on screen, from 0.</summary>
    public int Index { get; private set; }

    public bool Last => Index == steps - 1;

    /// <summary>The question is still to come this time or at a later start.</summary>
    public bool Asks => !look.Current.TourSeen;

    public event Action? Changed;

    /// <summary>The window opens. Remembered at the start of the intro: one that was cut short doesn't come back either.</summary>
    public void Open()
    {
        if (look.Current.IntroSeen)
        {
            return;
        }

        look.Change(settings => settings.IntroSeen = true);
        Go(WelcomeStep.Intro);
    }

    /// <summary>The intro again, from Settings.</summary>
    public void PlayIntro()
    {
        if (Step != WelcomeStep.Intro)
        {
            Go(WelcomeStep.Intro);
        }
    }

    public void IntroOver()
    {
        if (Step == WelcomeStep.Intro)
        {
            Go(WelcomeStep.Nothing);
        }
    }

    /// <summary>Nothing is installing, failing or running: the time to ask.</summary>
    public void Quiet()
    {
        if (Step == WelcomeStep.Nothing && look.Current.IntroSeen && Asks)
        {
            Go(WelcomeStep.Question);
        }
    }

    /// <summary>No longer the time: the question goes away unanswered and comes back later.</summary>
    public void Disturbed()
    {
        if (Step == WelcomeStep.Question)
        {
            Go(WelcomeStep.Nothing);
        }
    }

    public void Answer(bool yes)
    {
        if (Step == WelcomeStep.Question)
        {
            look.Change(settings => settings.TourSeen = true);
            Start(yes ? WelcomeStep.Tour : WelcomeStep.Nothing);
        }
    }

    /// <summary>The tour from the start, whatever was seen before.</summary>
    public void StartTour()
    {
        look.Change(settings => settings.TourSeen = true);
        Start(WelcomeStep.Tour);
    }

    public void Next()
    {
        if (Step != WelcomeStep.Tour)
        {
            return;
        }

        if (Last)
        {
            Go(WelcomeStep.Nothing);
            return;
        }

        ++Index;
        Changed?.Invoke();
    }

    public void Back()
    {
        if (Step == WelcomeStep.Tour && Index > 0)
        {
            --Index;
            Changed?.Invoke();
        }
    }

    /// <summary>Skip or Esc, wherever it is.</summary>
    public void Skip()
    {
        if (Step == WelcomeStep.Question)
        {
            Answer(false);
        }
        else if (Step != WelcomeStep.Nothing)
        {
            Go(WelcomeStep.Nothing);
        }
    }

    private void Start(WelcomeStep step)
    {
        Index = 0;
        Go(step);
    }

    private void Go(WelcomeStep step)
    {
        Step = step;
        Changed?.Invoke();
    }
}
