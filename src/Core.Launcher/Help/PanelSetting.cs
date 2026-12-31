using System.Text.Json.Nodes;

namespace Core.Launcher;

/// <summary>One plain setting of the admin panel that Corey can change when told to: where it is read, how it is saved, what it may be.</summary>
/// <param name="Name">In the middle of a sentence: "gifting".</param>
/// <param name="Typed">How it is asked for; the first setting that fits is it, so the longer names come first.</param>
/// <param name="Path">Where the answer to <paramref name="Get"/> has it, "timing/regionFallback".</param>
/// <param name="Body">The change, from its JSON value.</param>
/// <param name="Page">The panel page it is on.</param>
/// <param name="Most">Above 0 it is a number from <paramref name="Least"/> on.</param>
/// <param name="Counts">When players notice.</param>
internal sealed record PanelSetting(string Id, string Name, string Typed, string Get, string Post, string Path, Func<JsonNode?, JsonObject> Body, string Page,
    string Counts, decimal Least = 0, decimal Most = 0, string Unit = "", bool Whole = true)
{
    private const string Settings = "/admin/api/settings";
    private const string Matchmaking = "/admin/api/matchmaking/overview";
    private const string SaveMatchmaking = "/admin/api/matchmaking/config";
    private const string NextMatch = "Counts from the next match.";
    private const string NextLogin = "Players get it at their next login.";

    /// <summary>The ranges are the backend's own (settings/store.js, store/gifting.js, battlepass/season1.js).</summary>
    public static readonly PanelSetting[] All =
    [
        new("voice", "Vivox voice chat", @"\bvivox\b|\bvoice\b", Settings, Settings, "vivoxVoice", value => new() { ["vivoxVoice"] = value }, "#/settings", NextLogin),
        new("giftlimit", "gifts a day", @"\bgifts?\b.*\b(?:a|per|each|every) day\b|\bgift(?:ing)? limit\b|\bdaily gifts?\b", Settings, Settings, "giftingDailyLimit", value => new() { ["giftingDailyLimit"] = value }, "#/shop", NextLogin, 1, 1000),
        new("giftpass", "gifting the Battle Pass", @"\bgift\w*\b.*\bbattle ?pass|\bbattle ?pass\b.*\bgift", Settings, Settings, "giftingBattlePass", value => new() { ["giftingBattlePass"] = value }, "#/shop", NextLogin),
        new("giftself", "gifting yourself", @"\bgift\w*\b.*\b(?:yourself|myself|themsel(?:f|ves)|self|own)\b", Settings, Settings, "giftingYourself", value => new() { ["giftingYourself"] = value }, "#/shop", NextLogin),
        new("gifting", "gifting", @"\bgift(?:s|ing)?\b", Settings, Settings, "gifting", value => new() { ["gifting"] = value }, "#/shop", NextLogin),
        new("vbuckpacks", "the store's V-Bucks packs", @"\bv[ -]?bucks? packs?\b", Settings, Settings, "vbuckPacks", value => new() { ["vbuckPacks"] = value }, "#/shop", NextLogin),
        new("unreleasedislands", "Unreleased Creative Islands", @"\bunreleased\b.*\bislands?\b|\bislands?\b.*\bunreleased\b", Settings, Settings, "unreleasedIslands", value => new() { ["unreleasedIslands"] = value }, "#/settings", NextLogin),
        new("supercharged", "Supercharged XP", @"\bsuper ?charged\b", Settings, Settings, "superchargedXp/enabled", value => new() { ["superchargedXp"] = new JsonObject { ["enabled"] = value } }, "#/battlepass", NextMatch),
        new("xp", "XP from matches", @"\bxp multiplier\b|\bmatch xp\b", "/admin/api/battlepass/overview", "/admin/api/battlepass/config", "config/xpMultiplier", value => new() { ["xpMultiplier"] = value }, "#/battlepass", NextMatch, 0.1m, 10, "x", Whole: false),
        new("fallback", "Cross-Region Fallback", @"\bregion fallback\b", Matchmaking, SaveMatchmaking, "timing/regionFallback", value => new() { ["timing"] = new JsonObject { ["regionFallback"] = value } }, "#/matchmaking", NextMatch),
        new("bothealth", "the bots' health", @"\bbots?'?s?\b.*\b(?:health|hp)\b|\b(?:health|hp)\b.*\bbots?\b", Matchmaking, SaveMatchmaking, "bots/startingHealth", value => new() { ["bots"] = new JsonObject { ["startingHealth"] = value } }, "#/matchmaking", NextMatch, 1, 100),
        new("botshield", "the bots' shield", @"\bbots?'?s?\b.*\bshields?\b|\bshields?\b.*\bbots?\b", Matchmaking, SaveMatchmaking, "bots/startingShield", value => new() { ["bots"] = new JsonObject { ["startingShield"] = value } }, "#/matchmaking", NextMatch, 0, 100),
        new("botfight", "the Bot vs bot fight chance", @"\bbots?\b.*\bfight\w*\b", Matchmaking, SaveMatchmaking, "bots/botFightChance", value => new() { ["bots"] = new JsonObject { ["botFightChance"] = value } }, "#/matchmaking", NextMatch, 0, 100, " %"),
        new("structures", "the storm shields' building limit", @"\b(?:structure|building|storm ?shield) limit\b", Settings, Settings, "structureLimit", value => new() { ["structureLimit"] = value }, "#/settings", "Counts from the next Save the World match.", 1, 100000),
        new("shophour", "the hour the shop changes (UTC)", @"\bshop (?:hour|time)\b", "/admin/api/shop", "/admin/api/shop", "rotationHour", value => new() { ["rotationHour"] = value }, "#/shop", "The shop follows it at once.", 0, 23, ":00"),
    ];

    public bool IsSwitch => Most == 0;

    public static PanelSetting? Find(string id) => All.FirstOrDefault(setting => setting.Id == id);

    public JsonNode? Node(JsonNode now) => Path.Split('/').Aggregate((JsonNode?)now, (node, part) => node?[part]);

    /// <summary>What it is, in words.</summary>
    public string Read(JsonNode now)
    {
        var node = Node(now);
        return IsSwitch ? node?.GetValue<bool>() == true ? "on" : "off"
            : node is null ? "the game's own"
            : decimal.TryParse(node.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number) ? HostOrder.Plain(number) + Unit
            : node.ToString() switch { "none" => "without a limit", "epic" => "as Epic had it", var other => other };
    }
}
