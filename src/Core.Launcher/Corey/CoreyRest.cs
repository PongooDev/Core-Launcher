namespace Core.Launcher;

/// <summary>How he takes being let go, by the height he fell, and what he says to it now and then. No screen in here.</summary>
public sealed class Drops(Random random)
{
    /// <summary>From here on, in the window's units, a fall is no small one, and a high one.</summary>
    public const double Middle = 90, High = 260;

    /// <summary>How long his words stay.</summary>
    public const double WordsStay = 2600;

    private static readonly string[] Words = ["Again!", "Whee!", "I meant to do that", "Ta-da!", "Do that again!", "Smooth landing"];

    private string? _last;

    public static string Reaction(double height, bool thrown) => thrown || height >= High ? "drop_high" : height >= Middle ? "drop_middle" : "drop_small";

    /// <summary>About one time in four, never the same twice in a row.</summary>
    public string? Say()
    {
        if (random.Next(4) != 0)
        {
            return null;
        }

        var others = Words.Where(word => word != _last).ToArray();
        return _last = others[random.Next(others.Length)];
    }
}

/// <summary>When he sits down, for how long, and what he does while he sits: on an edge ("sit") or on the ground ("ground").</summary>
public sealed class Sitting(Random random)
{
    /// <summary>On his feet between two rests, and the length of one, in milliseconds.</summary>
    public const double UpAtLeast = 45_000, UpAtMost = 90_000, AtLeast = 20_000, AtMost = 60_000;

    private double _next = double.NaN;
    private string _last = "";

    /// <summary>When he gets up again.</summary>
    public double Until { get; private set; } = double.NegativeInfinity;

    public static bool IsSitting(string animation) => animation is "sit" or "ground" || animation.StartsWith("sit_") || (animation.StartsWith("ground_") && animation != "ground_up");

    public bool IsDue(double now)
    {
        if (double.IsNaN(_next))
        {
            _next = now + UpAtLeast * 0.6 + random.NextDouble() * (UpAtMost - UpAtLeast);
        }

        return now >= _next;
    }

    public void SitDown(double now)
    {
        Until = now + AtLeast + random.NextDouble() * (AtMost - AtLeast);
        // Also when something gets him up early he stays up for a while.
        _next = Until + UpAtLeast + random.NextDouble() * (UpAtMost - UpAtLeast);
    }

    public void GetUp(double now)
    {
        if (now < Until)
        {
            Until = double.NegativeInfinity;
            _next = now + UpAtLeast + random.NextDouble() * (UpAtMost - UpAtLeast);
        }
    }

    /// <summary>The next thing to do while he sits, never the same twice in a row.</summary>
    /// <param name="edge">His legs hang over an edge.</param>
    public Doing Next(bool edge, double now)
    {
        var sits = edge ? "sit" : "ground";
        (int Weight, Doing What)[] choices =
        [
            (3, new(sits, random.Next(4000, 9000))), (2, new($"{sits}_look", 0)), (1, new($"{sits}_yawn", 0)), (1, new($"{sits}_doze", 0)),
            edge ? (4, new("sit_swing", 1920 * random.Next(3, 6))) : (3, new("ground_lean", 0)),
        ];
        var others = choices.Where(choice => choice.What.Animation != _last).ToArray();
        var pick = random.Next(others.Sum(choice => choice.Weight));
        var what = others.First(choice => (pick -= choice.Weight) < 0).What;
        _last = what.Animation;
        return what;
    }
}
