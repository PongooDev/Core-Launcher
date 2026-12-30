namespace Core.Launcher;

/// <summary>What the intro shows at one moment. Opacities are 0 to 1; <c>Bolt</c> is a cell of intro-bolts.png, or null.</summary>
/// <param name="BoltPlace">The bolt's left edge from the window's middle, in the storm's pixels.</param>
/// <param name="Anim">What he was last told to play, at <c>Since</c>; null until the logo is there. intro_morph leads into wave and idle by itself.</param>
public readonly record struct IntroMoment(double Sky, double Flash, int? Bolt, int BoltPlace, string? Anim, double Since, double Words, double Cover);

/// <summary>
/// The first intro, about 8 s: the storm comes up, one bolt far off, one that strikes and leaves the logo, which turns into
/// Corey; he waves, and the launcher shows through. One flash only, soft and fading. Without animations: the logo, then him.
/// </summary>
public static class IntroPlan
{
    public const double Strike = 1700;
    public const double FlashPeak = 0.35;
    public const int StillLength = 3600;

    private const double Logo = Strike + 90;
    private const double Morph = Logo + 800;
    private const double WordsFrom = 4700;
    private const double LeaveFrom = 7500;
    private const double LeaveFor = 700;

    public static double Length(bool still) => still ? StillLength : LeaveFrom + LeaveFor;

    public static IntroMoment At(double ms, bool still)
    {
        if (still)
        {
            return ms < 1200 ? new(1, 0, null, 0, "intro_logo", 0, 0, 1) : new(1, 0, null, 0, "idle", 1200, 1, 1);
        }

        var (bolt, place) = ms switch
        {
            >= 850 and < 940 => ((int?)1, -84),
            >= Strike and < Strike + 90 => (0, -24),
            >= Strike + 90 and < Strike + 210 => (3, -24),
            _ => (null, 0),
        };
        var (anim, since) = ms switch
        {
            < Logo => ((string?)null, 0d),
            < Morph => ("intro_logo", Logo),
            _ => ("intro_morph", Morph),
        };
        return new(Ramp(ms, 0, 700), ms < Strike ? 0 : FlashPeak * (1 - Ramp(ms, Strike, 700)), bolt, place, anim, since, Ramp(ms, WordsFrom, 400), 1 - Ramp(ms, LeaveFrom, LeaveFor));
    }

    private static double Ramp(double ms, double from, double time) => Math.Clamp((ms - from) / time, 0, 1);
}
