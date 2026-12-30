using Core.Launcher.Hosting.Servers;

namespace Core.Launcher.Hosting.Discord;

/// <summary>
/// The mode of the match the player is in, from the backend's session listing. The listing doesn't say which session is the
/// player's (the launcher doesn't know the account's id), so the mode counts only when every session with players has the same.
/// </summary>
public static class MatchMode
{
    public const string SaveTheWorld = "Save the World";
    public const string BattleRoyale = "Battle Royale";

    /// <param name="own">What a server of this launcher hosts, by its login; null for anyone else's server.</param>
    /// <param name="creativeInside">The build has Creative and no server of its own for it: a Battle Royale session may then be an island.</param>
    public static string? Of(IReadOnlyList<ListedSession> sessions, Func<string, ServerAssignment?> own, bool creativeInside)
    {
        var modes = sessions.Where(session => session.Players is { Current: > 0 }).Select(session => Mode(session, own, creativeInside)).Distinct().ToList();
        return modes.Count == 1 ? modes[0] : null;
    }

    private static string? Mode(ListedSession session, Func<string, ServerAssignment?> own, bool creativeInside) =>
        own(session.OwnerName)?.Playlist is { } playlist ? playlist.Name
        : session.GameMode switch
        {
            "FORTPVE" or "FORTOUTPOST" => SaveTheWorld,
            "FORTATHENA" when !creativeInside => BattleRoyale,
            _ => null,
        };
}
