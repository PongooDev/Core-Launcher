namespace Core.Launcher.Hosting.Discord;

/// <summary>
/// The pictures of Core's Discord application (Developer Portal, Rich Presence, Art Assets). Discord shows nothing for a key
/// it doesn't have, so only the keys in <see cref="Uploaded"/> are sent: once a picture is uploaded there, add its key here.
/// The files are named after their keys (tools/corey/discord.py makes them).
/// </summary>
public static class DiscordArt
{
    public const string Logo = "core_logo";

    public const string Corey = "state_corey";

    public static readonly IReadOnlySet<string> Uploaded = new HashSet<string> { Logo, Corey, "state_hosting", "state_launcher", "state_lobby", "state_match", "state_starting" };

    public static string StateKey(PresenceStage stage, bool hosting) => stage switch
    {
        PresenceStage.Launcher => hosting ? "state_hosting" : "state_launcher",
        PresenceStage.Starting => "state_starting",
        PresenceStage.Lobby => "state_lobby",
        PresenceStage.Match => "state_match",
        _ => Corey,
    };

    /// <summary>The small picture for a state: its own, else Corey, else none (the logo alone).</summary>
    public static string? Small(PresenceStage stage, bool hosting, IReadOnlySet<string> uploaded) =>
        StateKey(stage, hosting) is var key && uploaded.Contains(key) ? key : uploaded.Contains(Corey) ? Corey : null;
}
