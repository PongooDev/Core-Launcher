using System.Globalization;
using System.Text.RegularExpressions;

namespace Core.Launcher;

/// <summary>
/// "Give Bob 500 V-Bucks": something for Corey to do in the admin panel, as typed. Only a sentence that tells him to do it
/// is one; "how do I give Bob V-Bucks" is a question. <see cref="BackendAdminActions"/> says what it would change, and
/// nothing changes before a yes. Bans, kicks, deleting, resetting, passwords, admins and addresses are never an order.
/// </summary>
/// <param name="Target">The setting, the reward's part, or empty.</param>
/// <param name="Value">"on", "off", a number, or a name of the kind's own.</param>
/// <param name="Rest">What else was said, as it was typed: a player, an item, a text, the modes.</param>
internal sealed partial record HostOrder(HostOrderKind Kind, string Target = "", string Value = "", string Rest = "")
{
    /// <summary>The game modes that pay V-Bucks (Core-Backend settings/store.js rewardModes), and how they are typed.</summary>
    public static readonly (string Id, string Name, string Typed)[] RewardModes =
        [("solo", "Solo", "solos?"), ("duos", "Duos", "duos?"), ("squads", "Squads", "squads?"), ("fiftyFifty", "50v50", "50 ?v ?50s?"), ("ltms", "LTMs", "ltms?|limited[ -]time modes?")];

    /// <summary>As Core-Backend matchmaking/regions.js. The longer names first: "na east" isn't "na".</summary>
    private static readonly (string Code, string Typed)[] Regions =
        [("NAE", "na[ -]?east|nae|us[ -]?east"), ("NAW", "na[ -]?west|naw|us[ -]?west"), ("NA", "na|north america|usa"), ("EU", "eu|europe"), ("OCE", "oce|oceania|australia"), ("BR", "br|brazil"), ("ASIA", "asia")];

    public static HostOrder? Parse(string typed)
    {
        var raw = Trimmed(typed);
        var text = raw.ToLowerInvariant();
        if (!Verb().IsMatch(text) || Never().IsMatch(text))
        {
            return null;
        }

        return Notice(raw, text) ?? Rewards(text) ?? Player(raw, text) ?? Shop(text) ?? Challenges(text) ?? Region(text) ?? Setting(text) ?? Named(raw, text);
    }

    /// <summary>Taking something from a player for good: he leaves that to the host.</summary>
    public static bool HandsOff(string typed) => Final().IsMatch(Trimmed(typed));

    /// <summary>Whether it tells him to do something rather than asks how.</summary>
    public static bool IsOne(string typed) => Verb().IsMatch(Trimmed(typed).ToLowerInvariant());

    /// <summary>Whether an offer's label does what was typed: "turn off bots" isn't "Turn on bots".</summary>
    public static bool Fits(string typed, string label)
    {
        var text = Trimmed(typed).ToLowerInvariant();
        return label.StartsWith("Turn ", StringComparison.Ordinal) ? Switch(text) is { } on && label.StartsWith($"Turn {on} ", StringComparison.Ordinal)
            : Number(text) is { } number && Regex.IsMatch(label, $@"(?<!\d){Regex.Escape(Plain(number))}(?!\d)");
    }

    public static bool IsYes(string typed) => Yes().IsMatch(typed);

    public static bool IsNo(string typed) => No().IsMatch(typed);

    /// <summary>The one number in it: null for none, for two, and for one below zero.</summary>
    public static decimal? Number(string text)
    {
        var numbers = Digits().Matches(Modes().Replace(text, " "));
        if (numbers.Count != 1 || numbers[0].Groups["minus"].Success)
        {
            return null;
        }

        var digits = numbers[0].Groups["thousands"].Success ? Separators().Replace(numbers[0].Groups["thousands"].Value, "") : numbers[0].Groups["plain"].Value;
        return decimal.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? numbers[0].Groups["k"].Success ? number * 1000 : number : null;
    }

    /// <summary>On or off, when the sentence says so.</summary>
    private static string? Switch(string text) => Off().IsMatch(text) ? "off" : On().IsMatch(text) ? "on" : null;

    /// <summary>Without the manners around it: "hey corey can you ... pls".</summary>
    private static string Trimmed(string typed)
    {
        var text = typed.Trim();
        for (var last = ""; last != text;)
        {
            last = text;
            text = Before().Replace(After().Replace(text, ""), "");
        }

        return text;
    }

    private static HostOrder? Notice(string raw, string text)
    {
        if (NoticeOff().IsMatch(text))
        {
            return new(HostOrderKind.Notice, Value: "off");
        }

        return Announce().Match(raw) is { Success: true } match ? new(HostOrderKind.Notice, Value: "on", Rest: match.Groups["text"].Value.Trim().Trim('"', '“', '”')) : null;
    }

    private static HostOrder? Rewards(string text)
    {
        if (!Vbucks().IsMatch(text))
        {
            return null;
        }

        var (kill, win) = (Kill().IsMatch(text), Win().IsMatch(text));
        var modes = string.Join(',', RewardModes.Where(mode => Regex.IsMatch(text, $@"\b(?:{mode.Typed})\b")).Select(mode => mode.Id));
        if (kill || win)
        {
            var part = kill && win ? "both" : kill ? "perKill" : "perWin";
            return Number(text) is { } amount ? new(HostOrderKind.Rewards, part, Plain(amount), modes)
                : Switch(text) is { } on ? new(HostOrderKind.Rewards, "enabled", on) : new(HostOrderKind.Rewards, part, "", modes);
        }

        return text.Contains("reward", StringComparison.Ordinal) && Switch(text) is { } all ? new(HostOrderKind.Rewards, "enabled", all) : null;
    }

    private static HostOrder? Player(string raw, string text)
    {
        var gives = Gives().IsMatch(text);
        var sets = Sets().IsMatch(text);
        if (Packs().IsMatch(text))
        {
            return null;
        }

        if (Vbucks().IsMatch(text) && (gives || sets) && HasDigit().IsMatch(text))
        {
            return new(HostOrderKind.Vbucks, gives ? "add" : "set", Number(text) is { } amount ? Plain(amount) : "", raw);
        }

        if (Levels().IsMatch(text) && (gives || sets) && !NotALevel().IsMatch(text) && HasDigit().IsMatch(text))
        {
            var by = text.Contains("levels", StringComparison.Ordinal);
            return new(SaveTheWorld().IsMatch(text) ? HostOrderKind.CommanderLevel : HostOrderKind.Level, by ? "add" : "set", Number(text) is { } level ? Plain(level) : "", raw);
        }

        if (!gives && !text.StartsWith("unlock", StringComparison.Ordinal))
        {
            return null;
        }

        if (FullLocker().IsMatch(text))
        {
            return new(HostOrderKind.Locker, Rest: raw);
        }

        if (Xp().IsMatch(text) && !Times().IsMatch(text) && HasDigit().IsMatch(text))
        {
            return new(HostOrderKind.Xp, Rest: raw);
        }

        // Only a name or a locker thing: "give me ammo" is a cheat command's business.
        return gives && !Vbucks().IsMatch(text) && !Xp().IsMatch(text) && Gives().Replace(raw, "").Trim() is { Length: > 3 } item ? new(HostOrderKind.Item, Rest: item) : null;
    }

    private static HostOrder? Shop(string text)
    {
        if (!text.Contains("shop", StringComparison.Ordinal) || Packs().IsMatch(text) || Gifts().IsMatch(text))
        {
            return null;
        }

        if (ShopHour().Match(text) is { Success: true } match)
        {
            var hour = int.Parse(match.Groups["hour"].Value, CultureInfo.InvariantCulture);
            var half = match.Groups["half"].Value;
            hour = half == "pm" && hour < 12 ? hour + 12 : half == "am" && hour == 12 ? 0 : hour;
            return new(HostOrderKind.Number, "shophour", hour.ToString(CultureInfo.InvariantCulture));
        }

        return text.Contains("custom", StringComparison.Ordinal) ? new(HostOrderKind.Shop, Value: "custom")
            : OldShop().IsMatch(text) ? new(HostOrderKind.Shop, Value: "fnbr")
            : NewShop().IsMatch(text) ? new(HostOrderKind.Shop, Value: "random") : null;
    }

    private static HostOrder? Challenges(string text) =>
        AllWeeks().IsMatch(text) ? new(HostOrderKind.Challenges, Value: Season().Match(text) is { Success: true } season ? season.Groups[1].Value : "") : null;

    private static HostOrder? Region(string text)
    {
        if (!RegionWord().IsMatch(text) || text.Contains("fallback", StringComparison.Ordinal))
        {
            return null;
        }

        var left = text;
        var codes = new List<string>();
        foreach (var (code, typed) in Regions)
        {
            var without = Regex.Replace(left, $@"\b(?:{typed})\b", " ");
            if (without != left)
            {
                codes.Add(code);
                left = without;
            }
        }

        return codes.Count > 0 ? new(HostOrderKind.Regions, Value: string.Join(',', codes)) : EveryRegion().IsMatch(text) ? new(HostOrderKind.Regions) : null;
    }

    private static HostOrder? Setting(string text)
    {
        if (Xp().IsMatch(text) && Times().Match(text) is { Success: true } times)
        {
            var value = times.Groups["word"].Value switch { "double" => 2, "triple" => 3, "normal" or "single" => 1, _ => Number(times.Groups["times"].Success ? times.Groups["times"].Value : text) };
            return new(HostOrderKind.Number, "xp", value is { } many ? Plain(many) : "");
        }

        foreach (var setting in PanelSetting.All.Where(setting => Regex.IsMatch(text, setting.Typed)))
        {
            if (setting.IsSwitch)
            {
                return Switch(text) is { } on ? new(HostOrderKind.Switch, setting.Id, on) : null;
            }

            if (HasDigit().IsMatch(text))
            {
                return new(HostOrderKind.Number, setting.Id, Number(text) is { } number ? Plain(number) : "");
            }
        }

        return null;
    }

    /// <summary>A mode or an event by its name; the backend's own lists say whether there is one.</summary>
    private static HostOrder? Named(string raw, string text)
    {
        if (Switch(text) is not { } on || NotANamedOne().IsMatch(text))
        {
            return null;
        }

        var name = SwitchWords().Replace(raw, " ").Trim();
        return name.Length > 2 ? new(HostOrderKind.Named, Value: on, Rest: name) : null;
    }

    internal static string Plain(decimal number) => number.ToString("0.##", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(?:set|make|change|put|turn|switch|enable|disable|activate|deactivate|start|stop|give|gimme|add|grant|send|announce|tell|post|refresh|reroll|randomi[sz]e|shuffle|unlock|allow|raise|lower|increase|decrease|bring back|pay|hide|clear|use|only|let|don'?t|do not|double|triple|\d[\d.,]*k? v[ -]?bucks? (?:per|for|a|each|every))\b")]
    private static partial Regex Verb();

    [GeneratedRegex(@"\b(?:ban|bans|unban|kick|delete|wipe|erase|password|admins?|owner|tokens?|api ?key|ip|ips|ports?|trust\w*|remote|address|register|registration|e-?mail|uninstall|hosting|more regions?)\b")]
    private static partial Regex Never();

    [GeneratedRegex(@"^(?:delete|remove|wipe|reset|erase)\b.*\b(?:accounts?|players?|progress|profiles?|stats|levels?|inventory|locker|battle ?pass|v-?bucks)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Final();

    [GeneratedRegex(@"^\W*(?:y|yes|yep|yeah|yea|yup|ye|ja|ok|okay|k|sure|do it|do that|go ahead|go for it|go on|confirm|confirmed|please do|pls do)(?: (?:please|pls|plz|do it|do that|corey|sure|go ahead|bro))*\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex Yes();

    [GeneratedRegex(@"^\W*(?:n|no|nope|nah|nein|stop|cancel|leave it|never ?mind|nvm|dont|don'?t|don'?t do (?:it|that)|forget it|wait)(?: (?:thanks|thx|please|pls|corey|bro|leave it|dont|don'?t))*\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex No();

    [GeneratedRegex(@"^(?:(?:hey|yo|hi|hello|ok|okay|corey|bro|pls|plz|please|now|then|and|just|go|also|(?:can|could|would|will) (?:you|u|ya)|i (?:want|need) (?:(?:you|u) )?to|i wanna|let'?s|lets)\b[\s,!]*)", RegexOptions.IgnoreCase)]
    private static partial Regex Before();

    [GeneratedRegex(@"(?:[\s,.!?]+(?:pls|plz|please|for me|bro|thx|thanks|thank you|corey|now|right now|again)|[\s.!?]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex After();

    [GeneratedRegex(@"(?<![\w.,-])(?<minus>-)?(?:(?<thousands>\d{1,3}(?:[.,]\d{3})+)|(?<plain>\d{1,12}(?:\.\d{1,2})?))(?<k>k)?(?![\w]|[.,]\d)")]
    private static partial Regex Digits();

    [GeneratedRegex("[.,]")]
    private static partial Regex Separators();

    /// <summary>Numbers that are none: 50v50, a build ("on 14.60"), a season.</summary>
    [GeneratedRegex(@"\b\d+ ?v ?\d+\w*|\b(?:on|for|in) \d{1,2}\.\d{2}\b|\bseason \d+")]
    private static partial Regex Modes();

    [GeneratedRegex(@"\d")]
    private static partial Regex HasDigit();

    [GeneratedRegex(@"^(?:disable|deactivate|stop|hide|clear|don'?t|do not)\b|^(?:turn|switch|put|set)\b.*\boff\b")]
    private static partial Regex Off();

    [GeneratedRegex(@"^(?:enable|activate|start|allow|unlock|bring back|let)\b|^(?:turn|switch|put|set)\b.*\bon\b|^add\b")]
    private static partial Regex On();

    [GeneratedRegex(@"^(?:turn off|turn|switch|disable|hide|clear|stop|take down)\b.*\b(?:announcement|(?:lobby )?notice)\b(?!.*\bon\b)")]
    private static partial Regex NoticeOff();

    [GeneratedRegex(@"^(?:announce|tell (?:everyone|everybody|all (?:the )?players|the players|them all)|post an? (?:announcement|notice)|(?:set|change|make|put|add|send|write)(?: up)?(?: the| an?)? (?:lobby )?(?:announcement|notice))\s*(?:to say|that says|saying|that|to|:|,)?\s+(?<text>.{2,})$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Announce();

    [GeneratedRegex(@"\bv[ -]?bucks?\b|\bvbux\b")]
    private static partial Regex Vbucks();

    [GeneratedRegex(@"\b(?:kills?|elims?|eliminations?)\b")]
    private static partial Regex Kill();

    [GeneratedRegex(@"\b(?:wins?|victory|victories|dubs?)\b")]
    private static partial Regex Win();

    [GeneratedRegex(@"^(?:give|gimme|add|grant|send)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Gives();

    [GeneratedRegex("^(?:set|make|change|put|raise|lower|increase|decrease)\\b")]
    private static partial Regex Sets();

    [GeneratedRegex(@"\bpacks?\b")]
    private static partial Regex Packs();

    [GeneratedRegex(@"\b(?:lvls?|levels?)\b")]
    private static partial Regex Levels();

    [GeneratedRegex(@"\b(?:bots?|tiers?|weapons?|items?|shield|storm|faction)\b")]
    private static partial Regex NotALevel();

    [GeneratedRegex(@"\b(?:stw|save the world|commander|homebase|power)\b")]
    private static partial Regex SaveTheWorld();

    [GeneratedRegex(@"\b(?:full|whole) locker\b|\b(?:all|every)\b.*\b(?:skins?|cosmetics?|outfits?|emotes?)\b")]
    private static partial Regex FullLocker();

    [GeneratedRegex(@"\bxp\b")]
    private static partial Regex Xp();

    [GeneratedRegex(@"\b(?<word>double|triple|normal|single)\b|(?<![\w.])(?<times>\d+(?:\.\d+)?) ?x\b|\bx ?(?<times>\d+(?:\.\d+)?)(?![\w.])|\b(?:multiplier|multiply|times)\b")]
    private static partial Regex Times();

    [GeneratedRegex(@"\bgift")]
    private static partial Regex Gifts();

    [GeneratedRegex(@"\b(?:reset|rotat\w*|refresh\w*|chang\w*|hour|time)\b.*?\b(?:at|to)\s+(?<hour>1?\d|2[0-3])(?::00)?\s?(?<half>am|pm)?\b(?!:)")]
    private static partial Regex ShopHour();

    [GeneratedRegex(@"\b(?:histor\w*|epic'?s?|original|normal|real|old)\b")]
    private static partial Regex OldShop();

    [GeneratedRegex(@"\b(?:random\w*|shuffle|re-?roll|refresh|new)\b")]
    private static partial Regex NewShop();

    [GeneratedRegex(@"^(?:unlock|enable|activate|turn on|give)\b.*\b(?:all|every)\b.*\b(?:weeks?|weekly|challenges?|quests?)\b")]
    private static partial Regex AllWeeks();

    [GeneratedRegex(@"\bseason (\d{1,2})\b")]
    private static partial Regex Season();

    [GeneratedRegex(@"\bregions?\b|\bonly\b.*\bservers?\b|\bservers?\b.*\bonly\b")]
    private static partial Regex RegionWord();

    [GeneratedRegex(@"\b(?:all|every|any) regions?\b|\bregions? to (?:all|every|any)\b")]
    private static partial Regex EveryRegion();

    [GeneratedRegex(@"\b(?:bots?|ais?|ltms|modes|playlists|events?$|music|corey|voice|server|servers|hosting|backend|launcher|cheats?|commands?|remote|everything)\b")]
    private static partial Regex NotANamedOne();

    [GeneratedRegex(@"^(?:turn|switch|put|set|enable|disable|activate|deactivate|start|stop|allow|bring back|add|don'?t|do not)\b|\b(?:on|off|the|ltms?|limited time|modes?|playlists?|event|events)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SwitchWords();
}

internal enum HostOrderKind { Switch, Number, Rewards, Shop, Challenges, Regions, Notice, Vbucks, Level, CommanderLevel, Xp, Locker, Item, Named }
