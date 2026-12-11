using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Core.Launcher.Hosting.Servers;

/// <summary>Windows Firewall's network profiles, as its rules and NET_FW_PROFILE_TYPE2 number them.</summary>
[Flags]
public enum FirewallProfiles
{
    None = 0,
    Domain = 1,
    Private = 2,
    Public = 4,
    All = Domain | Private | Public,
}

/// <summary>A rule's protocol, by its IANA number as Windows Firewall keeps it.</summary>
public enum FirewallProtocol
{
    Tcp = 6,
    Udp = 17,
}

/// <summary>A port or a range of ports: "5060", "7777-7800".</summary>
public sealed record PortRange(int First, int Last)
{
    public static PortRange One(int port) => new(port, port);

    public override string ToString() => First == Last
        ? First.ToString(CultureInfo.InvariantCulture)
        : $"{First.ToString(CultureInfo.InvariantCulture)}-{Last.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>"5062-5199" or "5060"; null for anything else, a port outside 1-65535 or a range that runs backwards.</summary>
    public static PortRange? TryParse(string? text)
    {
        var parts = (text ?? "").Trim().Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first))
        {
            return null;
        }

        var last = first;
        if (parts.Length == 2 && !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out last))
        {
            return null;
        }

        return first is >= 1 and <= 65535 && last >= first && last <= 65535 ? new PortRange(first, last) : null;
    }
}

/// <summary>An inbound allow rule the launcher keeps for hosting: its name, protocol and local ports, and what it is for.</summary>
public sealed record FirewallRule(string Name, FirewallProtocol Protocol, IReadOnlyList<PortRange> Ports, string Purpose)
{
    public string PortsText => string.Join(",", Ports);

    /// <summary>"UDP 7777-7800, 15000-15100: the game servers".</summary>
    public string Describe() => $"{Protocol.ToString().ToUpperInvariant()} {string.Join(", ", Ports)}: {Purpose}";
}

/// <summary>
/// The rules hosting for other PCs needs right now and the profiles they cover (<see cref="HostingFirewall.Plan"/>); no
/// rules when nobody but this PC connects.
/// </summary>
public sealed record FirewallPlan(IReadOnlyList<FirewallRule> Rules, FirewallProfiles Profiles, string ProfilesReason)
{
    public static readonly FirewallPlan None = new([], FirewallProfiles.None, "");

    public bool IsEmpty => Rules.Count == 0;

    /// <summary>A stable text of what the plan opens, so the same plan is offered once per launch.</summary>
    public string Key => string.Join(";", Rules.Select(rule => $"{rule.Name}|{rule.Protocol}|{rule.PortsText}")) + $"#{(int)Profiles}";
}

/// <summary>A rule as Windows Firewall has it (only what <see cref="HostingFirewall.Covers"/> compares).</summary>
public sealed record ExistingFirewallRule(string Name, FirewallProtocol? Protocol, string LocalPorts, FirewallProfiles Profiles, bool Enabled = true, bool Inbound = true, bool Allow = true);

/// <summary>
/// The network settings of this PC's Core-Backend that decide who connects to it and on which ports, read from the files
/// the backend itself reads (Core-Backend's network.js, settings/store.js, config.js and vivox/service.js): its data
/// folder's network.json (the admin panel's remote access) and settings.json (the voice switch),
/// then its folder's config.json, then the backend's defaults. The launcher passes the backend only --port and --data.
/// </summary>
public sealed record BackendNetwork(bool RemoteAccess, int QosPingPort, bool Voice, int SipPort, PortRange? RtpPorts)
{
    /// <summary>Core-Backend's defaults: remote access off, QoS pings on Epic's UDP 22222, Vivox SIP on 5060 with RTP on 5062-5199.</summary>
    public static readonly BackendNetwork Defaults = new(false, 22222, true, 5060, new PortRange(5062, 5199));

    public static BackendNetwork Read(string? dataFolder, string? backendFolder)
    {
        var config = ReadObject(backendFolder, "config.json");
        var network = ReadObject(dataFolder, "network.json");
        var settings = ReadObject(dataFolder, "settings.json");

        var remoteAccess = Bool(network, "remoteAccess") ?? Bool(config, "remoteAccess") ?? Defaults.RemoteAccess;
        var qos = Port(config, "qosPingPort") ?? Defaults.QosPingPort;
        var sip = Port(config, "vivoxSipPort") ?? Defaults.SipPort;
        var rtp = config is { } values && values.TryGetProperty("vivoxRtpPorts", out var rtpValue)
            ? PortRange.TryParse(rtpValue.ValueKind == JsonValueKind.Number ? rtpValue.GetRawText() : rtpValue.ValueKind == JsonValueKind.String ? rtpValue.GetString() : null) ?? Defaults.RtpPorts
            : Defaults.RtpPorts;
        // settings/store.js: vivoxVoice is on unless the admin panel saved false.
        var voice = Bool(settings, "vivoxVoice") != false;
        return new BackendNetwork(remoteAccess, qos, voice, sip, rtp);
    }

    private static JsonElement? ReadObject(string? folder, string name)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        try
        {
            var path = Path.Combine(folder, name);
            if (!File.Exists(path))
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static bool? Bool(JsonElement? values, string name) =>
        values is { } element && element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    // 0 turns the QoS responder or the SIP server off (config.js); anything else outside 0-65535 the backend refuses.
    private static int? Port(JsonElement? values, string name) =>
        values is { } element && element.TryGetProperty(name, out var value) && value.TryGetInt32(out var port) && port is >= 0 and <= 65535 ? port : null;
}

/// <summary>What Windows Firewall has for Core's hosting (<c>WindowsFirewall.Read</c>).</summary>
/// <param name="Rules">The rules of <see cref="HostingFirewall.Group"/>.</param>
/// <param name="BlockedPrograms">Programs Core runs (node.exe, the game) that an enabled inbound block rule names: a declined
/// "Allow access" prompt leaves one, and a block rule wins over any allow rule.</param>
public sealed record FirewallState(IReadOnlyList<ExistingFirewallRule> Rules, IReadOnlyList<string> BlockedPrograms);

/// <summary>The rules hosting needs right now, what Windows Firewall has (null when it couldn't be read) and whether that covers them.</summary>
public sealed record HostingFirewallStatus(FirewallPlan Plan, FirewallState? State, bool Covered)
{
    /// <summary>Whether Windows has rules of <see cref="HostingFirewall.Group"/> to remove.</summary>
    public bool HasRules => State is { Rules.Count: > 0 };

    /// <summary>One or two plain sentences for Settings: what is open, what isn't, and a block rule that wins over them.</summary>
    public string Message
    {
        get
        {
            var text = State is null ? "Couldn't read Windows Firewall's rules."
                : Plan.IsEmpty ? "Nothing needs opening: only this PC connects (remote access is off in your backend's admin panel and you don't host for a friend's backend)."
                : Covered ? $"Windows Firewall lets other PCs reach {string.Join(", ", Plan.Rules.Select(rule => $"{rule.Protocol.ToString().ToUpperInvariant()} {string.Join(", ", rule.Ports)}"))}."
                : $"Windows Firewall may block players on other PCs. Needed: {string.Join("; ", Plan.Rules.Select(rule => rule.Describe()))}.";
            return State is { BlockedPrograms.Count: > 0 } state
                ? $"{text} Windows Firewall also has a rule blocking {string.Join(" and ", state.BlockedPrograms)} (left by a declined \"Allow access\" prompt), which wins over any allow rule: remove it under Windows Security → Firewall → Allow an app through firewall."
                : text;
        }
    }
}

/// <summary>What <see cref="HostingFirewall.Plan"/> needs to know about this PC's hosting.</summary>
/// <param name="Hosting">Game servers run here (Settings → Servers → Host servers).</param>
/// <param name="Servers">How many (<see cref="ServerPlan.For"/>).</param>
/// <param name="FriendBackend">The servers host for a friend's backend, whose players come from other PCs.</param>
/// <param name="OwnBackend">This PC's own Core-Backend, with its network settings; null for a friend's or when unknown.</param>
/// <param name="BackendPort">The TCP port this PC's backend listens on.</param>
/// <param name="ConnectedProfiles">The profiles of the networks this PC is connected to; null when Windows couldn't say.</param>
public sealed record FirewallInputs(bool Hosting, int Servers, bool FriendBackend, BackendNetwork? OwnBackend, int BackendPort, FirewallProfiles? ConnectedProfiles);

/// <summary>
/// The Windows Firewall rules that let other PCs reach this PC's hosting (Core-Backend #538): a friend on the LAN reached
/// the host's backend but the game's UDP was blocked, so they hung on the loading screen and went back to the lobby. The
/// rules are inbound allows for exactly the ports Core uses, kept in one group (<see cref="Group"/>) so they are found,
/// replaced and removed together, and added in one elevated step only after the player agreed
/// (<see cref="AddScript"/>, <see cref="ElevatedStartInfo"/>). The firewall itself is never turned off.
/// </summary>
public static class HostingFirewall
{
    /// <summary>The rules' group (New-NetFirewallRule -Group, INetFwRule.Grouping).</summary>
    public const string Group = "Core-Launcher";

    /// <summary>
    /// A game server's net driver takes the engine's URL port, 7777, or the next free one after it; its beacon (the
    /// server's matchmaking beacon host) Fortnite's 15000 and up. The defaults are the ranges MarvelcoCode's working
    /// rules opened (Core-Backend #538), widened when more servers run than they hold.
    /// </summary>
    public static readonly PortRange GamePorts = new(7777, 7800);

    public static readonly PortRange BeaconPorts = new(15000, 15100);

    public const string GameRuleName = "Core game servers (UDP)";
    public const string BackendRuleName = "Core-Backend (TCP)";
    public const string QosRuleName = "Core region ping (UDP)";
    public const string VoiceUdpRuleName = "Core voice chat (UDP)";
    public const string VoiceTcpRuleName = "Core voice chat SIP (TCP)";

    /// <summary>
    /// The rules for who connects from other PCs right now. The game servers' UDP whenever they host for a friend's
    /// backend or for this PC's backend with remote access on; this PC's backend's own TCP port, its QoS ping port and,
    /// while voice chat is on, the Vivox emulator's SIP and RTP ports, whenever its remote access is on. Nothing while
    /// only this PC connects (remote access off, the backend's default), so nothing is opened then.
    /// <para>
    /// Profiles: a rule applies by the kind of network this PC's own adapter is on, not by where a connection comes from,
    /// so a port forwarded from the internet arrives on the home network's profile too. Private and Domain are always
    /// covered; Public only when a network this PC is connected to is Public (Windows 10 and 11 make a new network Public
    /// until the player says otherwise), and all three when Windows couldn't say, as MarvelcoCode's rules did.
    /// </para>
    /// </summary>
    public static FirewallPlan Plan(FirewallInputs inputs)
    {
        var rules = new List<FirewallRule>();
        var own = inputs.FriendBackend ? null : inputs.OwnBackend;
        var othersJoin = inputs.FriendBackend || own is { RemoteAccess: true };
        if (inputs.Hosting && othersJoin)
        {
            var servers = Math.Max(1, inputs.Servers);
            rules.Add(new FirewallRule(GameRuleName, FirewallProtocol.Udp, [Widened(GamePorts, servers), Widened(BeaconPorts, servers)],
                "the game servers, so players on other PCs can load into matches"));
        }

        if (own is { RemoteAccess: true })
        {
            if (inputs.BackendPort is > 0 and <= 65535)
            {
                rules.Add(new FirewallRule(BackendRuleName, FirewallProtocol.Tcp, [PortRange.One(inputs.BackendPort)], "your backend, so friends can log in and matchmake"));
            }

            if (own.QosPingPort > 0)
            {
                rules.Add(new FirewallRule(QosRuleName, FirewallProtocol.Udp, [PortRange.One(own.QosPingPort)], "the region pings your backend answers, so friends see a ping"));
            }

            if (own.Voice && own.SipPort > 0)
            {
                var udp = new List<PortRange> { PortRange.One(own.SipPort) };
                if (own.RtpPorts is { } rtp)
                {
                    udp.Add(rtp);
                }

                rules.Add(new FirewallRule(VoiceUdpRuleName, FirewallProtocol.Udp, udp, "voice chat (SIP and audio), while voice chat is on in your admin panel"));
                rules.Add(new FirewallRule(VoiceTcpRuleName, FirewallProtocol.Tcp, [PortRange.One(own.SipPort)], "voice chat sign-in (SIP over TCP)"));
            }
        }

        if (rules.Count == 0)
        {
            return FirewallPlan.None;
        }

        var (profiles, reason) = inputs.ConnectedProfiles switch
        {
            null => (FirewallProfiles.All, "Windows didn't say which kind of network this PC is on, so the rules cover every kind (Domain, Private and Public)."),
            { } connected when connected.HasFlag(FirewallProfiles.Public) => (FirewallProfiles.All,
                "This PC is on a network Windows calls Public, so the rules cover Public networks too (Windows makes a new network Public until you set it to Private)."),
            _ => (FirewallProfiles.Domain | FirewallProfiles.Private, "The rules cover Private and Domain networks, the kind this PC is on, and not Public ones (cafés, hotels)."),
        };
        return new FirewallPlan(rules, profiles, reason);
    }

    /// <summary>
    /// Whether the launcher offers the rules (the prompt): while the setting is on, Windows Firewall was read and lacks
    /// some of a non-empty plan, and that plan wasn't offered already this launch (<paramref name="offeredKey"/>, so
    /// "Not now" isn't asked again until what is needed changes).
    /// </summary>
    public static bool ShouldOffer(bool askToOpenFirewall, HostingFirewallStatus? status, string? offeredKey) =>
        askToOpenFirewall && status is { Covered: false, State: not null, Plan.IsEmpty: false } && status.Plan.Key != offeredKey;

    /// <summary>A default range, or longer when more servers run than it holds (twice as many ports, for restarts that overlap).</summary>
    private static PortRange Widened(PortRange range, int servers) =>
        new(range.First, Math.Min(65535, Math.Max(range.Last, range.First + 2 * servers - 1)));

    /// <summary>
    /// Whether Windows already has the plan: for each rule, enabled inbound allow rules of <see cref="Group"/> with its
    /// protocol whose profiles include the plan's, together covering every one of its ports.
    /// </summary>
    public static bool Covers(IEnumerable<ExistingFirewallRule> existing, FirewallPlan plan)
    {
        var usable = existing.Where(rule => rule.Enabled && rule.Inbound && rule.Allow && (rule.Profiles & plan.Profiles) == plan.Profiles).ToList();
        foreach (var rule in plan.Rules)
        {
            var open = new HashSet<int>();
            foreach (var match in usable.Where(candidate => candidate.Protocol == rule.Protocol))
            {
                foreach (var range in ParsePorts(match.LocalPorts))
                {
                    for (var port = range.First; port <= range.Last; ++port)
                    {
                        open.Add(port);
                    }
                }
            }

            if (rule.Ports.Any(range => Enumerable.Range(range.First, range.Last - range.First + 1).Any(port => !open.Contains(port))))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>"7777-7800,15000-15100" as Windows Firewall writes a rule's LocalPorts; entries it can't read (names such as RPC) are left out.</summary>
    public static IReadOnlyList<PortRange> ParsePorts(string? text) =>
        [.. (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(PortRange.TryParse).OfType<PortRange>()];

    /// <summary>The profiles as New-NetFirewallRule's -Profile takes them: "Domain,Private" or "Any".</summary>
    public static string ProfileArgument(FirewallProfiles profiles) => (profiles & FirewallProfiles.All) == FirewallProfiles.All
        ? "Any"
        : string.Join(",", new[] { FirewallProfiles.Domain, FirewallProfiles.Private, FirewallProfiles.Public }.Where(flag => profiles.HasFlag(flag)));

    /// <summary>
    /// The PowerShell the elevated step runs: removes the group's old rules (so a changed plan replaces them) and adds the
    /// plan's, each an inbound allow for its protocol and ports only. Exit code 0 when every rule was added.
    /// </summary>
    public static string AddScript(FirewallPlan plan)
    {
        if (plan.IsEmpty)
        {
            throw new ArgumentException("There are no rules to add.", nameof(plan));
        }

        var script = new StringBuilder();
        script.Append("$ErrorActionPreference = 'Stop'\n");
        script.Append("try {\n");
        script.Append($"  Remove-NetFirewallRule -Group {Quote(Group)} -ErrorAction SilentlyContinue\n");
        foreach (var rule in plan.Rules)
        {
            script.Append($"  New-NetFirewallRule -DisplayName {Quote(rule.Name)} -Group {Quote(Group)} -Description {Quote($"Core-Launcher: {rule.Purpose}")}")
                .Append(" -Direction Inbound -Action Allow")
                .Append($" -Protocol {rule.Protocol.ToString().ToUpperInvariant()} -LocalPort {string.Join(",", rule.Ports.Select(range => Quote(range.ToString())))}")
                .Append($" -Profile {ProfileArgument(plan.Profiles)} | Out-Null\n");
        }

        script.Append("  exit 0\n} catch {\n  exit 1\n}\n");
        return script.ToString();
    }

    /// <summary>The PowerShell that removes every rule of <see cref="Group"/>, and only those.</summary>
    public static string RemoveScript() =>
        $"$ErrorActionPreference = 'Stop'\ntry {{\n  Remove-NetFirewallRule -Group {Quote(Group)} -ErrorAction SilentlyContinue\n  exit 0\n}} catch {{\n  exit 1\n}}\n";

    /// <summary>
    /// Windows PowerShell running <paramref name="script"/> as administrator: one UAC prompt, no profile, no window,
    /// the script passed as -EncodedCommand (UTF-16LE in Base64) so nothing in it needs quoting on the command line.
    /// </summary>
    public static ProcessStartInfo ElevatedStartInfo(string script)
    {
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        return new ProcessStartInfo(Path.Combine(system, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand {EncodedCommand(script)}",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
    }

    public static string EncodedCommand(string script) => Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

    /// <summary>A PowerShell single-quoted string.</summary>
    private static string Quote(string text) => $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";
}
