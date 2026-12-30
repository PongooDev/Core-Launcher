using System.Text.RegularExpressions;
using Core.Launcher.Hosting.Backend;

namespace Core.Launcher.Hosting.Discord;

public enum PresenceStage
{
    Launcher,

    /// <summary>The game runs but hasn't logged in to the backend yet.</summary>
    Starting,

    /// <summary>The game runs and the backend can't say where the player is.</summary>
    Playing,
    Lobby,
    Match,
}

/// <summary>What the status is made from: only what the launcher or its backend knows, and nothing that names a person or a PC.</summary>
/// <param name="Version">The build's version ("14.60"): the one being played, else the selected one.</param>
/// <param name="GameStarted">When the game started; null with none running.</param>
/// <param name="Mode">The mode of the match, when it is certain.</param>
/// <param name="Servers">Servers here that are ready for players; 0 when not hosting.</param>
/// <param name="Players">Players in them; null while the backend hasn't said.</param>
public sealed record PresenceFacts(PresenceStage Stage, string? Version = null, DateTimeOffset? GameStarted = null, string? Mode = null, int Servers = 0, int? Players = null);

/// <summary>
/// The words of the Discord activity (CoreV2 #467). It never says who is logged in or where: no account names, ids or
/// addresses, so every part is a fixed text, a number, or a version that <see cref="Build"/> checked.
/// </summary>
public static partial class PresenceText
{
    public const string InLauncher = "In the launcher";
    public const string Starting = "Starting the game";
    public const string InGame = "In the game";
    public const string InLobby = "In the lobby";
    public const string InMatch = "In a match";

    public static PresenceStage Stage(PlayerActivity activity, bool backendCanSay, bool wasOnline, bool hasWindow = true) => activity switch
    {
        PlayerActivity.Match => PresenceStage.Match,
        PlayerActivity.Lobby => PresenceStage.Lobby,
        // Offline after the lobby is a game that lost its connection or is closing, not one that starts.
        _ => !hasWindow || (backendCanSay && !wasOnline) ? PresenceStage.Starting : PresenceStage.Playing,
    };

    public static DiscordActivity Activity(PresenceFacts facts) => Activity(facts, DiscordArt.Uploaded);

    internal static DiscordActivity Activity(PresenceFacts facts, IReadOnlySet<string> uploaded)
    {
        var build = Build(facts.Version, facts.Mode == MatchMode.SaveTheWorld);
        var hosting = Hosting(facts.Servers, facts.Players);
        var (details, state) = facts.Stage == PresenceStage.Launcher
            ? (hosting ?? build) is { } second ? (InLauncher, second) : (null, InLauncher)
            : (build ?? "Fortnite", facts.Stage switch
            {
                PresenceStage.Starting => Starting,
                PresenceStage.Lobby => InLobby,
                PresenceStage.Match => facts.Mode is { } mode ? $"{InMatch}, {mode}" : InMatch,
                _ => InGame,
            });

        var small = DiscordArt.Small(facts.Stage, hosting is not null, uploaded);
        return new DiscordActivity(details, state, facts.Stage == PresenceStage.Launcher ? null : facts.GameStarted,
            DiscordArt.Logo, facts.Stage != PresenceStage.Launcher && hosting is not null ? hosting : "Core",
            small, small is null ? null : facts.Stage == PresenceStage.Launcher ? InLauncher : state);
    }

    /// <summary>"Hosting 3 servers, 12 players"; null when none is ready.</summary>
    public static string? Hosting(int servers, int? players) => servers <= 0 ? null
        : $"Hosting {(servers == 1 ? "1 server" : $"{servers} servers")}{players switch { null => "", 1 => ", 1 player", { } count => $", {count} players" }}";

    /// <summary>"Fortnite 14.60, Chapter 2 Season 4". Null for a version that isn't plain numbers: a build's files can say anything.</summary>
    public static string? Build(string? version, bool saveTheWorld = false)
    {
        var plain = version?.Trim() ?? "";
        return !PlainVersion().IsMatch(plain) ? null
            : Season(plain) is { } season && !saveTheWorld ? $"Fortnite {plain}, {season}" : $"Fortnite {plain}";
    }

    /// <summary>
    /// The Battle Royale season of a version: its major number from 3.0 on. Season 1 began with 1.8 and Season 2 with 1.11;
    /// before that there was none.
    /// </summary>
    public static string? Season(string version)
    {
        if (!Version.TryParse(version, out var parsed))
        {
            return null;
        }

        return (parsed.Major, parsed.Minor) switch
        {
            (1, < 8) => null,
            (1, < 11) => "Season 1",
            (1 or 2, _) => "Season 2",
            (>= 3 and <= 9, _) => $"Season {parsed.Major}",
            (10, _) => "Season X",
            (>= 11 and <= 18, _) => $"Chapter 2 Season {parsed.Major - 10}",
            (>= 19 and <= 22, _) => $"Chapter 3 Season {parsed.Major - 18}",
            _ => null,
        };
    }

    [GeneratedRegex(@"^\d{1,2}\.\d{1,2}(\.\d{1,2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainVersion();
}
