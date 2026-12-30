namespace Core.Launcher;

/// <summary>
/// What the intro shows at one moment. Opacities and parts are 0 to 1, places are the scene's pixels: right of the window's
/// middle, up from the ground.
/// </summary>
/// <param name="Slide">How far the island still has to slide until it rests.</param>
/// <param name="Distant">The light behind the clouds.</param>
/// <param name="Bolt">The bolt that strikes.</param>
/// <param name="Bus">Its place; null when it isn't there.</param>
/// <param name="Anim">What he was last told to play, at <c>Since</c>; null before he jumps. The logo's animations lead into each other.</param>
/// <param name="Size">His size, of the scene's pixels; the last part goes to his size on Home.</param>
/// <param name="Leave">His way from the hill to his place on Home; <c>Open</c> is how far the storm has opened.</param>
public readonly record struct IntroMoment(double Sky, double Slide, double Distant, double Bolt, double Flash, double Glow, (double X, double Y)? Bus,
    string? Anim, double Since, double X, double Y, double Size, double Words, double Leave, double Open);

/// <summary>
/// The first intro, 9 to 10 s: the bus crosses the storm, he jumps and glides, lightning strikes where he lands and leaves the
/// logo, which breaks open: Corey. CORE comes letter by letter; then he runs and leaps through the storm onto Home. All
/// times hang on the strike, which can wait for the music's beat. One flash only, soft and fading. Without animations: the
/// logo, then him.
/// </summary>
public static class IntroPlan
{
    public const double Strike = 4300, StrikeFirst = 3700, StrikeLast = 5000;

    /// <summary>Until here the strike may still move: the bus is about to come.</summary>
    public const double Decides = 1100;

    public const double FlashPeak = 0.35;
    public const int StillLength = 3600;

    // From here on counted from the strike.
    public const double Jump = -2100, Glide = -1450, Logo = 60, Crack = 500, Pop = Crack + 560, Burst = Pop + 70, Shake = Pop + 860;
    public const double Letters = 1500, LetterGap = 110, LetterTime = 420, WordsAt = 2050, Run = 3800, Leap = 4120, Landed = 4720, End = 5000;

    /// <summary>His run before the leap, and where the bus lets him out.</summary>
    private const double RunUp = 24, DoorX = -50, DoorY = 78;

    private const double Third = 1d / 3;

    public static double Length(bool still, double strike = Strike) => still ? StillLength : strike + End;

    /// <summary>When it strikes, for a beat that comes <paramref name="beat"/> from now; the usual time when that doesn't fit.</summary>
    public static double StrikeFor(double now, double? beat) =>
        now <= Decides && now + beat is >= StrikeFirst and <= StrikeLast and var at ? at : Strike;

    public static IntroMoment At(double ms, bool still, double strike = Strike)
    {
        if (still)
        {
            var logo = ms < 1200;
            return new(1, 0, 0, 0, 0, logo ? 0.6 : 0, null, logo ? "intro_logo" : "idle", logo ? 0 : 1200, 0, 0, 1, logo ? 0 : 1, 0, 0);
        }

        var t = ms - strike;
        var (anim, since) = t switch
        {
            < Jump => ((string?)null, 0d),
            < Glide => ("tumble", Jump),
            < Logo => ("glide", Glide),
            < Crack => ("intro_logo", Logo),
            < Run => ("intro_crack", Crack),
            < Leap => ("run", Run),
            < Landed => ("jump", Leap),
            _ => ("land", Landed),
        };
        var (x, y, size) = Flight(t);
        return new(
            Ramp(ms, 0, 700),
            Math.Pow(1 - Ramp(ms, 0, strike), 1.6),
            Math.Max(Pulse(ms, 500), Math.Max(Pulse(t, -1250), Pulse(t, 2700))),
            t < -30 ? 0 : t < 60 ? 1 : 0.55 * (1 - Ramp(t, 60, 150)),
            t < 0 ? 0 : FlashPeak * (1 - Ramp(t, 0, 700)),
            t < Crack ? 0 : t < Burst ? Ramp(t, Crack, Burst - Crack) : 1 - Ramp(t, Burst, 600),
            Bus(t),
            anim, strike + since, x, y, size,
            Ramp(t, WordsAt, 300),
            Smooth(Ramp(t, Leap, Landed - Leap)),
            Math.Pow(Ramp(t, Leap + 50, Landed - Leap - 50), 1.7));
    }

    /// <summary>How high above its place a letter of CORE is, and how much of it shows.</summary>
    public static (double Up, double Shows) Letter(double ms, double strike, int letter)
    {
        var part = Ramp(ms - strike, Letters + letter * LetterGap, LetterTime);
        return (16 * Math.Abs(Math.Cos(part * Math.PI * 1.5)) * (1 - part) * (part < Third ? 1 : 0.5), Math.Min(1, part * 5));
    }

    /// <summary>The ground's jolt in the screen's pixels, 0 once it is over.</summary>
    public static (int X, int Y) Jolt(double ms, double strike)
    {
        (int, int)[] steps = [(3, 2), (-3, -2), (2, 3), (-2, -2), (2, 1), (-1, -2), (1, 1), (-1, 0)];
        var step = (ms - strike) / 48;
        return step >= 0 && step < steps.Length ? steps[(int)step] : (0, 0);
    }

    private static (double X, double Y)? Bus(double t)
    {
        var x = DoorX + (t - Jump) * 0.045;
        return x is > -150 and < 150 ? (x, DoorY + 1.5 * Math.Sin(t / 420)) : null;
    }

    private static (double X, double Y, double Size) Flight(double t)
    {
        if (t >= Run)
        {
            return (RunUp * Math.Pow(Ramp(t, Run, Leap - Run), 1.4), 0, 1);
        }

        if (t >= 0)
        {
            return (0, 0, 1);
        }

        // Head first out of the door, then hanging under the glider; nearer and nearer.
        var part = Ramp(t, Jump, -Jump);
        var x = DoorX * (1 - Smooth(part)) + 5 * Math.Sin(part * Math.PI * 2) * (1 - part);
        var fallen = Ramp(t, Jump, Glide - Jump);
        var y = t < Glide ? DoorY - 26 * fallen * fallen : (DoorY - 26) * Math.Pow(1 - Ramp(t, Glide, -Glide), 1.15);
        return (x, y, 0.17 + 0.83 * Math.Pow(part, 1.5));
    }

    private static double Pulse(double ms, double at) => ms < at ? 0 : Ramp(ms, at, 90) * (1 - Ramp(ms, at + 90, 600));

    private static double Smooth(double part) => part * part * (3 - 2 * part);

    private static double Ramp(double ms, double from, double time) => Math.Clamp((ms - from) / time, 0, 1);
}
