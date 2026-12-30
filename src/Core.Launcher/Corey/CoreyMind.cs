namespace Core.Launcher;

/// <summary>What he does next: an animation for some time, or a walk along his edge first (<see cref="Walk"/>), or to a certain place on it (<see cref="At"/>).</summary>
public readonly record struct Doing(string Animation, double Ms, bool Walk = false, bool Hop = false, double? At = null);

/// <summary>What he knows when he decides.</summary>
/// <param name="Room">How far he can walk where he is.</param>
/// <param name="Music">The launcher's music is to be heard.</param>
/// <param name="Fire">Where there is room for a campfire.</param>
/// <param name="Wide">There is room for the treadmill.</param>
public readonly record struct Around(double Room, bool Wide, bool OtherPlace, bool Night, bool Updating, string LookIdle, bool Music = false, double? Fire = null);

/// <summary>Picks what Corey does by himself. No screen in here, so it can be tested.</summary>
public sealed class CoreyMind(Random random)
{
    private string _last = "";

    public static bool IsNight(DateTime time) => time.Hour is >= 23 or < 6;

    public Doing Next(Around around)
    {
        if (around.Updating)
        {
            return new("build", 6990);
        }

        // Awake at night he first sits by a fire; after it he sleeps.
        var tired = _last == "campfire";
        if (around.Night && (tired || random.Next(5) != 0))
        {
            if (!tired && _last != "sleep" && around.Fire is { } fire)
            {
                _last = "campfire";
                return new("campfire", 0, At: fire);
            }

            _last = "sleep";
            return new("sleep", 3600 * random.Next(6, 12));
        }

        var choices = new List<(int Weight, Doing What)>
        {
            (4, new("idle", Between(3000, 6500))),
            (2, new("look", 3110)),
            (1, new("wave", 1200)),
            (2, new("eat", 2490 * 2)),
            (1, new("think", 3600)),
            (1, new("stretch", 0)),
            (1, new("scratch", 0)),
            (1, new("one_leg", 0)),
            (1, new("knock", 0)),
            (1, new(Dances[random.Next(Dances.Length)], 960 * 4)),
        };
        if (around.Room > 40)
        {
            choices.Add((6, new("idle", Between(900, 2500), Walk: true)));
        }

        if (around.Wide)
        {
            choices.Add((2, new("treadmill", 720 * random.Next(9, 15))));
        }

        if (around.OtherPlace)
        {
            choices.Add((2, new("idle", Between(900, 2500), Hop: true)));
        }

        if (around.Music)
        {
            choices.Add((4, new("headphones", 1920 * random.Next(4, 8))));
        }

        if (around.LookIdle != "idle")
        {
            choices.Add((4, new(around.LookIdle, 0)));
        }

        // Not the same twice in a row; only standing may repeat.
        choices.RemoveAll(choice => Key(choice.What) == _last && _last != "idle");
        var pick = random.Next(choices.Sum(choice => choice.Weight));
        foreach (var (weight, what) in choices)
        {
            pick -= weight;
            if (pick < 0)
            {
                _last = Key(what);
                return what;
            }
        }

        return choices[0].What;
    }

    public static readonly string[] Dances = ["dance_bounce", "dance_arms", "dance_slide", "dance_robot", "dance_hop", "dance_swing"];

    private static string Key(Doing what) => what.Walk ? "walk" : what.Hop ? "hop" : what.Animation;

    private double Between(int from, int to) => random.Next(from, to);
}

/// <summary>The party a click on Corey starts: how long, which dance when, and the clicks that find his secret.</summary>
public sealed class CoreyParty(Random random)
{
    /// <summary>A dance is 960 ms long; sixteen of them are the song's 15 seconds.</summary>
    public const double Beat = 960, Length = Beat * 16, SecretLength = Beat * 8;

    public const int SecretClicks = 10;

    private const double SecretWithin = 4000;

    private readonly List<double> _clicks = [];
    private readonly List<string> _dances = [];

    public bool On { get; private set; }

    /// <summary>The hidden dance.</summary>
    public bool Secret { get; private set; }

    public double Ends { get; private set; }

    /// <summary>A click: true when it starts a party. During one it only counts towards the secret.</summary>
    public bool Click(double now, out bool secret)
    {
        _clicks.Add(now);
        _clicks.RemoveAll(click => now - click > SecretWithin);
        secret = !Secret && _clicks.Count >= SecretClicks;
        if (secret)
        {
            _clicks.Clear();
            StartSecret(now);
            return true;
        }

        if (On)
        {
            return false;
        }

        Start(now, Length, false);
        return true;
    }

    public void StartSecret(double now) => Start(now, On ? Math.Max(SecretLength, Ends - now) : SecretLength, true);

    /// <summary>The dance for this moment, two beats each, never the same twice in a row.</summary>
    public string Dance(double now)
    {
        if (Secret)
        {
            // All of them, a beat each.
            return CoreyMind.Dances[(int)(Math.Max(0, Ends - now) / Beat) % CoreyMind.Dances.Length];
        }

        var turn = (int)(Math.Max(0, now - (Ends - Length)) / (Beat * 2));
        while (_dances.Count <= turn)
        {
            var others = CoreyMind.Dances.Where(dance => dance != _dances.LastOrDefault()).ToArray();
            _dances.Add(others[random.Next(others.Length)]);
        }

        return _dances[turn];
    }

    /// <summary>When the dance changes next.</summary>
    public double NextDance(double now)
    {
        var length = Secret ? Beat : Beat * 2;
        var left = Ends - now;
        return Math.Min(Ends, Ends - (Math.Ceiling(left / length) - 1) * length);
    }

    public bool IsOver(double now) => On && now >= Ends - 0.5;

    public void Stop() => (On, Secret) = (false, false);

    private void Start(double now, double length, bool secret)
    {
        (On, Secret, Ends) = (true, secret, now + length);
        _dances.Clear();
    }
}
