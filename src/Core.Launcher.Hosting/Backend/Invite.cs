using System.Net;

namespace Core.Launcher.Hosting.Backend;

/// <summary>What a friend needs to join: the launcher, the backend's address and the build.</summary>
/// <param name="Text">The message to send; empty when there is no address to give yet.</param>
/// <param name="Problem">What still keeps friends out; empty when nothing known does.</param>
/// <param name="PanelHelps">The problem is fixed on the admin panel's Friends page.</param>
public sealed record Invite(string Text, string Problem, bool PanelHelps)
{
    /// <summary>The admin panel's page with remote access and the public address.</summary>
    public const string FriendsPage = "#/friends";

    /// <summary>An invitation to this PC's own backend, from what it says about its network.</summary>
    public static Invite Own(string? build, RemoteAdminState state)
    {
        var internet = state.PublicAddress.Length > 0 ? new BackendEndpoint(state.PublicAddress, state.Port).ToString() : null;
        var networks = state.Networks.Where(host => host != state.PublicAddress && !IsUseless(host)).Select(host => new BackendEndpoint(host, state.Port).ToString()).ToList();
        if (internet is null && networks.Count == 0)
        {
            return new Invite("", "This PC isn't on a network a friend could reach it on.", false);
        }

        var lines = new List<string>();
        if (internet is not null)
        {
            lines.Add($"   {internet}");
        }

        if (networks.Count > 0)
        {
            lines.Add($"   {(internet is null ? "On my network or VPN" : "Or on my network or VPN")}: {string.Join(" or ", networks)}");
        }

        return new Invite(Message(build, lines),
            !state.RemoteAccess ? "Friends can't connect yet: remote access is off. Turn it on in the admin panel, under Friends."
            : internet is null ? "This works on your own network or VPN. For friends elsewhere, enter your public address in the admin panel, under Friends."
            : "",
            !state.RemoteAccess || internet is null);
    }

    /// <summary>An invitation to the friend's backend the player plays on.</summary>
    public static Invite Friends(string? build, string address) =>
        new(Message(build, [$"   {address.Trim()}"]), "This is your friend's address, not yours. Ask them before you pass it on.", false);

    private static string Message(string? build, IEnumerable<string> addresses) => string.Join(Environment.NewLine,
    [
        "Play on Core with me:",
        $"1. Get the launcher: {CoreLinks.Releases}",
        "2. In Settings, Backend, pick \"A friend's backend\" and enter this address:",
        .. addresses,
        build is null ? "3. Use the same Fortnite build as me, then press Play." : $"3. Use the same build as me, {build}, then press Play.",
    ]);

    /// <summary>An address Windows gave itself because there was no network.</summary>
    private static bool IsUseless(string host) => IPAddress.TryParse(host, out var address) && (address.IsIPv6LinkLocal || address.GetAddressBytes() is [169, 254, ..]);
}
