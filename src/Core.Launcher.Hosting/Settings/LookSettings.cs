namespace Core.Launcher.Hosting.Settings;

/// <summary>
/// How the launcher looks and sounds, and what Corey remembers. It has a file of its own, look.json
/// (<see cref="LookStore"/>): these change with a click anywhere, count at once, and must not make Settings ask about
/// unsaved changes or restart the backend. A launcher from before the redesign leaves the file alone.
/// </summary>
public sealed class LookSettings
{
    public const string DefaultTheme = "storm";
    public const string OwnTheme = "own";

    /// <summary>A preset's id, or <see cref="OwnTheme"/> for <see cref="OwnGradient"/>.</summary>
    public string Theme { get; set; } = DefaultTheme;

    /// <summary>The player's own gradient: darkest to lightest, then the two accents, as #RRGGBB. Null until one is made.</summary>
    public List<string>? OwnGradient { get; set; }

    /// <summary>The background pictures. Off shows the theme's gradient alone.</summary>
    public bool Pictures { get; set; } = true;

    /// <summary>The picture the launcher opened with, so the next start opens with another one.</summary>
    public string LastPicture { get; set; } = "";

    public bool Music { get; set; } = true;

    /// <summary>0 to 1.</summary>
    public double MusicVolume { get; set; } = 0.3;

    /// <summary>Plays the player's own mp3 files too (the Music folder in the data folder).</summary>
    public bool OwnMusic { get; set; }

    /// <summary>The track the launcher opened with, for the same reason.</summary>
    public string LastTrack { get; set; } = "";

    /// <summary>Off: he is nowhere in the launcher, <see cref="CoreyOnBuilds"/> or not.</summary>
    public bool Corey { get; set; } = true;

    /// <summary>Stands on Home's cards of the builds, in their season's look.</summary>
    public bool CoreyOnBuilds { get; set; } = true;

    /// <summary>Off: nothing moves by itself. Windows' own "animation effects" switch does the same.</summary>
    public bool Animations { get; set; } = true;

    /// <summary>Wears the selected build's season look, the default; otherwise <see cref="Outfit"/>.</summary>
    public bool MatchSeason { get; set; } = true;

    /// <summary>Names of looks or pieces from corey.json, worn when <see cref="MatchSeason"/> is off.</summary>
    public List<string> Outfit { get; set; } = [];

    /// <summary>What he has been given: streak and holiday outfits, secrets.</summary>
    public List<string> Unlocked { get; set; } = [];

    /// <summary>The llama comes along, once it is his.</summary>
    public bool Pet { get; set; } = true;

    /// <summary>Days in a row a game was started.</summary>
    public int StreakDays { get; set; }

    public int BestStreak { get; set; }

    /// <summary>The last day that counted, local time.</summary>
    public DateOnly? StreakDay { get; set; }

    /// <summary>When each build, by its name in Settings, was last played from here.</summary>
    public Dictionary<string, DateTimeOffset> LastPlayed { get; set; } = [];

    public bool IntroSeen { get; set; }

    /// <summary>The tour was taken or turned down.</summary>
    public bool TourSeen { get; set; }

    /// <summary>The version whose "what's new" was shown.</summary>
    public string NewsSeen { get; set; } = "";
}
