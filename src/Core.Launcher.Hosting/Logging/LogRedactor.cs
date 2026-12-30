using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Core.Launcher.Hosting.Logging;

/// <summary>
/// Takes out of a log line what mustn't leave the PC with it: addresses (all but this PC's own loopback), Windows user and PC
/// names, e-mails, passwords, tokens, keys and account ids. The same address or id gets the same number in every line, so the
/// log can still be followed. It would rather take out too much than too little; what it can't know is another player's name
/// in a line that doesn't mark it as one.
/// </summary>
public sealed partial class LogRedactor
{
    private const int Milliseconds = 2000;
    private const int MaxLine = 4000;

    /// <summary>Words that are in every log anyway: as a user or PC name they give nobody away, and replacing them would ruin it.</summary>
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "administrator", "backend", "client", "core", "default", "epic", "fortnite", "game", "host", "launcher", "local", "localhost", "owner", "player", "public", "server", "system", "test", "user", "users", "windows",
    };

    /// <summary>Hosts everyone's log has. Anything else in a web address may be somebody's server.</summary>
    private static readonly string[] PublicHosts = ["epicgames.com", "epicgames.dev", "fortnite.com", "unrealengine.com", "github.com", "githubusercontent.com", "nodejs.org", "discord.gg", "localhost"];

    private readonly List<(string Text, string Replacement)> _literals = [];
    private readonly Dictionary<string, string> _numbered = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _counts = [];

    /// <param name="names">Windows user names, PC names, player names, friends' names.</param>
    /// <param name="secrets">Passwords and addresses the launcher knows; taken out wherever they are, whatever they look like.</param>
    public LogRedactor(IEnumerable<(string Text, string Replacement)> names, IEnumerable<string> secrets)
    {
        foreach (var secret in secrets.Select(secret => secret.Trim()).Where(secret => secret.Length >= 4 && !IsLoopback(secret)))
        {
            Add(secret, "[removed]");
        }

        foreach (var (text, replacement) in names)
        {
            if (text.Trim() is { Length: >= 3 } name && !Common.Contains(name))
            {
                Add(name, replacement);
            }
        }

        // The longest first: a name may be part of another.
        _literals.Sort((a, b) => b.Text.Length.CompareTo(a.Text.Length));
    }

    private void Add(string text, string replacement)
    {
        _literals.Add((text, replacement));
        if (Uri.EscapeDataString(text) is var escaped && escaped != text)
        {
            _literals.Add((escaped, replacement));
        }
    }

    /// <summary>
    /// Finds the players' names in lines that mark them as such (the backend's logins, chat rooms and bans, a server's list of
    /// who is in the match), so that <see cref="Clean"/> takes them out of every other line too. Those of a match, bots among
    /// them, are numbered: who eliminated whom is often what a report is about.
    /// </summary>
    public void Learn(IEnumerable<string> lines)
    {
        var known = _literals.Select(literal => literal.Text).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            Match match;
            bool inMatch;
            try
            {
                var text = line.Length <= MaxLine ? line : line[..MaxLine];
                match = MatchMember().Match(text);
                inMatch = match.Success;
                if (!inMatch)
                {
                    match = PlayerName().Match(text);
                }
            }
            catch (RegexMatchTimeoutException)
            {
                continue;
            }

            foreach (var found in match.Groups["name"].Captures.Concat(match.Groups["other"].Captures))
            {
                if (Uri.UnescapeDataString(found.Value).Trim() is { Length: >= 3 } name && !Common.Contains(name) && !ServerLogin().IsMatch(name) && known.Add(name))
                {
                    Add(name, inMatch ? Number("name", name) : "[name]");
                }
            }
        }

        _literals.Sort((a, b) => b.Text.Length.CompareTo(a.Text.Length));
    }

    public string Clean(string line)
    {
        try
        {
            return CleanLine(line.Length <= MaxLine ? line : line[..MaxLine] + " [cut]");
        }
        catch (RegexMatchTimeoutException)
        {
            return "[a line was left out]";
        }
    }

    private string CleanLine(string line)
    {
        foreach (var (text, replacement) in _literals)
        {
            line = ReplaceWhole(line, text, replacement);
        }

        line = Brought().Replace(line, "$1[names]");
        line = UserFolder().Replace(line, "$1[user]");
        line = Login().Replace(line, "$1[name]");
        line = Xmpp().Replace(line, "$1[name]:");
        line = Email().Replace(line, "[e-mail]");
        line = PrivateKey().Replace(line, "[key]");
        line = Bearer().Replace(line, "$1 [token]");
        line = Jwt().Replace(line, "[token]");
        line = Secret().Replace(line, match => $"{match.Groups["name"].Value}{match.Groups["sep"].Value}[removed]");
        line = Url().Replace(line, match => IsPublic(match.Groups["host"].Value)
            ? $"{match.Groups["scheme"].Value}{match.Groups["host"].Value}{match.Groups["port"].Value}"
            : $"{match.Groups["scheme"].Value}{Address(match.Groups["host"].Value)}{match.Groups["port"].Value}");
        line = HostAndPort().Replace(line, match => IsPublic(match.Groups["host"].Value) || SourceFile().IsMatch(match.Groups["host"].Value)
            ? match.Value : $"{Address(match.Groups["host"].Value)}{match.Groups["port"].Value}");
        line = Lookup().Replace(line, match => IsPublic(match.Groups[2].Value) ? match.Value : $"{match.Groups[1].Value}{Address(match.Groups[2].Value)}");
        line = Reverse().Replace(line, "[address]");
        line = IPv6().Replace(line, match => IPAddress.TryParse(match.Value.Split('%')[0].Trim('[', ']'), out var address) && address.AddressFamily == AddressFamily.InterNetworkV6 ? Address(match.Value) : match.Value);
        line = IPv4().Replace(line, match => IPAddress.TryParse(match.Value, out _) ? Address(match.Value) : match.Value);
        line = Mac().Replace(line, "[address]");
        line = Guid().Replace(line, match => Number("id", match.Value));
        line = Hex().Replace(line, match => match.Length == 32 ? Number("id", match.Value) : "[key]");
        line = Base64().Replace(line, "[key]");
        return LongWord().Replace(line, match => LooksRandom(match.Value) ? "[key]" : match.Value);
    }

    private string Address(string text)
    {
        var plain = text.Trim('[', ']').Split('%')[0];
        if (!IPAddress.TryParse(plain, out var address))
        {
            // "[removed]" and "[friend]" are names that were taken out already.
            return text[0] == '[' || IsLoopback(plain) ? text : Number("address", plain);
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return IsLoopback(plain) ? text : Number(IsHome(address) ? "home address" : "address", address.ToString());
    }

    private string Number(string kind, string value)
    {
        if (!_numbered.TryGetValue(value, out var name))
        {
            var count = _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
            _numbered[value] = name = $"[{kind} {count}]";
        }

        return name;
    }

    /// <summary>127.0.0.1, ::1, and 0.0.0.0 ("every address of this PC"): the same on every PC.</summary>
    private static bool IsLoopback(string text)
    {
        var host = text.Trim('[', ']');
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(host, out var address) && (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)
                || (address.IsIPv4MappedToIPv6 && IPAddress.IsLoopback(address.MapToIPv4()))));
    }

    /// <summary>An address inside a home network. Still taken out, but the difference explains most "can't connect" reports.</summary>
    private static bool IsHome(IPAddress address)
    {
        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal
            : address.GetAddressBytes() is [10, ..] or [192, 168, ..] or [172, >= 16 and <= 31, ..] or [169, 254, ..] or [100, >= 64 and <= 127, ..];
    }

    private static bool IsPublic(string host) => IsLoopback(host)
        || PublicHosts.Any(known => host.Equals(known, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + known, StringComparison.OrdinalIgnoreCase));

    /// <summary>A long run of letters and digits that isn't made of words: enough digits, both cases, no short pieces.</summary>
    private static bool LooksRandom(string text) =>
        text.Count(char.IsAsciiDigit) >= 3 && text.Any(char.IsAsciiLetterUpper) && text.Any(char.IsAsciiLetterLower) && text.Split('_', '-').Length <= text.Length / 10;

    /// <summary>Replaces <paramref name="text"/> where it isn't a part of a longer word.</summary>
    private static string ReplaceWhole(string line, string text, string replacement)
    {
        for (var from = 0; (from = line.IndexOf(text, from, StringComparison.OrdinalIgnoreCase)) >= 0;)
        {
            var end = from + text.Length;
            if ((from > 0 && char.IsLetterOrDigit(line[from - 1]) && char.IsLetterOrDigit(text[0]) && !IsEscape(line, from))
                || (end < line.Length && char.IsLetterOrDigit(line[end]) && char.IsLetterOrDigit(text[^1])))
            {
                from = end;
                continue;
            }

            line = string.Concat(line.AsSpan(0, from), replacement, line.AsSpan(end));
            from += replacement.Length;
        }

        return line;
    }

    /// <summary>What ends at <paramref name="end"/> is "%20" or "\n", not a part of the word after it.</summary>
    private static bool IsEscape(string line, int end) =>
        (end >= 3 && line[end - 3] == '%' && char.IsAsciiHexDigit(line[end - 2]) && char.IsAsciiHexDigit(line[end - 1])) || (end >= 2 && line[end - 2] == '\\');

    // "C:\Users\Name\", "/home/name/", "C:\\Users\\Name" (JSON) and "%5CUsers%5CName".
    [GeneratedRegex("""((?:[\\/]+|%5C|%2F)(?:Users|home)(?:[\\/]+|%5C|%2F))(?:(?!%5C|%2F)[^\\/"'<>|:*?])+""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex UserFolder();

    [GeneratedRegex("""((?:[?&]|\b)(?:username|user_name|displayName|login|AUTH_LOGIN|epicusername|ownerName)["']?\s*[=:]\s*)(?:"[^"]*"|'[^']*'|[^\s&,;"']+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Login();

    // A chat room's member: "joined as Name:<account id>:V2:Fortnite:WIN::<id>".
    [GeneratedRegex(@"(\bas )[^:]{1,60}:(?=[0-9a-f]{32}\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Xmpp();

    [GeneratedRegex(@"[A-Z0-9._%+\-]+(?:@|%40)[A-Z0-9\-]+(?:\.[A-Z0-9\-]+)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Email();

    [GeneratedRegex(@"-----BEGIN [A-Z ]+-----.*", RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex PrivateKey();

    [GeneratedRegex(@"\b(bearer|basic)\s+(?!\[)[A-Za-z0-9+/=._~\-]{6,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Bearer();

    [GeneratedRegex(@"(?:\beg1~)?\beyJ[A-Za-z0-9_\-]{5,}(?:\.[A-Za-z0-9_\-]*){0,4}", RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Jwt();

    [GeneratedRegex("""(?:/core/api/presence\?username=|\bMUC \w+ \S+ as |\b(?:login|attempt)[^']{0,40} for '|\bunknown username '|\bRefused (?=.{1,60}'s login)|\b(?:Unb|B)anned the account )(?<name>[^&:'\r\n(]{1,60}?)(?=&|:|'|\s\(| for |$)""", RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex PlayerName();

    // CoreV2's AFortGameStateAthena and AFortPlayerControllerAthenaCreative: once for everyone who comes in, before any other
    // line about them. The rest is for those who never get that line: bots that are only named, or a log whose start is missing.
    // An eliminator without a name is the actor's ("NPC_Pawn_C_12"), which stays.
    [GeneratedRegex(@"\] (?:Battle Royale: (?<name>.{1,60}?) is a game member in squad |Creative: (?<name>.{1,60}?) has \d+ island\(s\) in their creative profile" +
        @"|Battle Royale bots: (?<name>.{1,60}?)'s death is stored \(cause \d+, (?:eliminated by (?!\w+_C_\d+\b)(?<other>.{1,60}?)(?=\)$|, no kill feed line|, no elimination credit|, respawns: ))?" +
        @"|Battle Royale bots: (?!\d+ )(?<name>.{1,60}?) (?:at \(-?\d|is down \(DBNO|picks up |jumps from the bus |leaves the warmup island|looks for a fight |follows its first path|uses |starts using " +
            @"|(?:is out, eliminated by|spots|revives|revived|spectates) (?!nobody\b|the |its |an? |\w+_C_\d+\b)(?<other>.{1,60}?)(?= \(| \d+ m away))" +
        @"|OnPostEarnedKill: (?<name>.{1,60}?) \(team \d" +
        @"|Battle Royale bots: \S+ names a bot (?<name>.{1,60}?) \(account id |VoiceChatToken: the game mode asked for (?<name>.{1,60}?)'s (?:login|join) token)", RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex MatchMember();

    // CoreV2's Bring cheat lists everybody, and a name may have a comma in it: the whole list goes.
    [GeneratedRegex(@"(LogFortCheats: (?:Bring: \S+ b|\S+: B)rought ).*", RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Brought();

    // The launcher's servers log in as these; a log is no use without them.
    [GeneratedRegex(@"^CoreServer-?\d*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex ServerLogin();

    // A name Node or Unreal couldn't look up.
    [GeneratedRegex(@"\b((?:ENOTFOUND|EAI_AGAIN|resolve(?: host)?:?)\s+)([A-Z0-9\-]+(?:\.[A-Z0-9\-]+)+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Lookup();

    // A provider's name for an address: "203-0-113-7.dsl.example.net".
    [GeneratedRegex(@"(?<![\d\-])\d{1,3}(?:[\-.]\d{1,3}){3}[\w\-]*(?:\.[a-z][\w\-]*){2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Reverse();

    // password=..., "access_token":"...", -AUTH_PASSWORD="...", token: ...; the word may be the end of a longer name (refresh_token).
    [GeneratedRegex("""(?<name>\b[\w\-]*(?:password|passwd|pwd|passphrase|token|secret|exchange_?code|api_?key|session_?key|aes_?key|encryption_?key|private_?key|credentials?|cookie|authorization|ticket|hwid|hardware_?id|signature))(?<sep>["']?\s*[=:]\s*)(?:"[^"]*"|'[^']*'|[^\s&,;"']+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Secret();

    [GeneratedRegex("""(?<scheme>\b[a-z][a-z0-9+.\-]*://)(?:[^\s/@"']*@)?(?<host>\[[^\]]{1,60}\]|[^\s/:?#"'<>)\]]+)(?<port>:\d{1,5})?""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Url();

    [GeneratedRegex(@"(?<![\w./\\\-])(?<host>(?:[a-z0-9\-]+\.)+[a-z]{2,24})(?<port>:\d{1,5})(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex HostAndPort();

    [GeneratedRegex(@"\.(?:c|cc|cpp|cs|css|dll|exe|h|hpp|html|inl|ini|js|json|log|mjs|pak|py|ts|txt|xaml)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex SourceFile();

    [GeneratedRegex(@"(?<![\w:.])\[?(?:[0-9a-f]{0,4}:){2,7}(?:(?:\d{1,3}\.){3}\d{1,3}|[0-9a-f]{1,4})?(?:%\w+)?\]?(?![\w:])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex IPv6();

    [GeneratedRegex(@"(?:(?<=%[0-9A-Fa-f]{2})|(?<![\d.]))\d{1,3}(?:\.\d{1,3}){3}(?![\d]|\.\d)", RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex IPv4();

    [GeneratedRegex(@"\b(?:[0-9a-f]{2}[:\-]){5}[0-9a-f]{2}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Mac();

    [GeneratedRegex(@"(?:(?<=%[0-9a-f]{2})|(?<![0-9a-f]))[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}(?![0-9a-f])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Guid();

    // Not a backend version's commit, "main-<hash>".
    [GeneratedRegex(@"(?<![0-9a-f]|main-)(?:0x)?[0-9a-f]{32,}(?![0-9a-f])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Hex();

    [GeneratedRegex(@"(?<![A-Za-z0-9+/])[A-Za-z0-9+/]{16,}={1,2}(?![A-Za-z0-9+/=])", RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex Base64();

    [GeneratedRegex(@"(?<![\w\-])[\w\-]{32,}(?![\w\-])", RegexOptions.CultureInvariant, Milliseconds)]
    private static partial Regex LongWord();
}
