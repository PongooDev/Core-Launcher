using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Core.Launcher;

/// <summary>What Corey can say: Help/answers.json, inside the exe. Its first line explains the fields.</summary>
public sealed record HelpData(
    string Skip,
    string Own,
    string Other,
    string Vague,
    Dictionary<string, string> Short,
    Dictionary<string, string> Swap,
    string[][] Same,
    string[] Unknown,
    string[] Unsure,
    string Nearest,
    string HostOnly,
    string[] Fine,
    string FriendsPanel,
    string NotRunning,
    string WrongBuild,
    BugWords Bug,
    string BugSay,
    string BugUpdate,
    string BugBuild,
    string BugSent,
    HelpEntry[] Answers,
    EventAnswers EventAnswers,
    HelpEvent[] Events,
    CommandAnswers CommandAnswers,
    HelpCommand[] Commands,
    QuizData Quiz,
    HelpTrouble[] Troubles,
    string SmallTrouble,
    string ServerDown,
    Dictionary<string, string> Doing)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip };

    private static readonly Lazy<HelpData> ReadOnce = new(Load);

    /// <summary>Read once, on whatever thread asks first.</summary>
    public static HelpData Shared => ReadOnce.Value;

    public static HelpData Load()
    {
        using var file = typeof(HelpData).Assembly.GetManifestResourceStream("Core.Launcher.Help.answers.json")
            ?? throw new InvalidOperationException("answers.json isn't in the exe");
        return JsonSerializer.Deserialize<HelpData>(file, Options)!;
    }
}

/// <param name="Also">Other ways to ask it.</param>
/// <param name="Whole">Patterns for a whole sentence with no word that says much, such as "what can you help me with".</param>
/// <param name="When">The first one whose <c>If</c> holds answers instead of <paramref name="Say"/>.</param>
/// <param name="More">What to try next when the first answer didn't help, one after the other.</param>
/// <param name="Do">Buttons, see <see cref="CoreyHelp"/>.</param>
/// <param name="Host">It is about the admin panel, so on a friend's backend it is the host's to do.</param>
/// <param name="Builds">"12.41-15.10", "10.40-": the builds that have it.</param>
/// <param name="Chip">Offered as a question to pick, the highest first; with <paramref name="ChipIf"/> only while that holds.</param>
/// <param name="Chat">Small talk: no "did that help?".</param>
public sealed record HelpEntry(
    string Id,
    string Ask,
    string[]? Also,
    string[]? Whole,
    [property: JsonConverter(typeof(OneOrMore))] string[]? Say,
    HelpWhen[]? When,
    [property: JsonConverter(typeof(OneOrMore))] string[]? More,
    string[]? Do,
    bool Host,
    string? Builds,
    int Chip,
    string? ChipIf,
    bool Chat,
    string? Special);

/// <summary>The words that make a sentence the description of a bug, and whose it is (<see cref="BugTalk"/>).</summary>
public sealed record BugWords(string Broken, string Game, string Backend, string Launcher);

public sealed record HelpWhen(string If, [property: JsonConverter(typeof(OneOrMore))] string[] Say, string[]? Do);

public sealed record EventAnswers(string How, string None, string Several, string Off);

/// <param name="Br">Added for a command only Battle Royale has.</param>
/// <param name="Stw">The same for Save the World.</param>
/// <param name="Friend">Added on a friend's backend.</param>
public sealed record CommandAnswers(string How, string Br, string Stw, string Friend);

/// <summary>A cheat command typed in a match's console. Corey only tells how to type it.</summary>
/// <param name="Words">Ways to ask for what it does.</param>
/// <param name="Mode">"br" or "stw", or null for both.</param>
/// <param name="Type">What comes after "cheat".</param>
/// <param name="Say">What it does, after "It".</param>
public sealed record HelpCommand(string Name, string[] Words, string? Mode, string? Builds, string Type, string Say);

/// <param name="Panel">Its name on the admin panel's Events page.</param>
/// <param name="Game">What to do in the game.</param>
/// <param name="Change">Whether he can start it himself.</param>
public sealed record HelpEvent(string Id, string Name, string? Panel, string[] Words, string Builds, string? How, string? Game, string? Say, bool Change = true);

/// <summary>A known failure and what to do about it. The line or message that showed it is never repeated.</summary>
/// <param name="Find">The launcher log's own line, without its time.</param>
/// <param name="Gone">A later line that says it is over; {n} is <paramref name="Find"/>'s first group.</param>
/// <param name="Shown">The same trouble in the words of Home, or of <see cref="ILauncherState.UpdateProblem"/>.</param>
/// <param name="Minor">It keeps nobody from playing.</param>
/// <param name="Was">Said when someone asks why it happened and it is over.</param>
public sealed record HelpTrouble(string? Find, string? Gone, string? Shown, bool Minor, string Say, string? Was, string[]? Do);

/// <summary>A string or a list of strings.</summary>
public sealed class OneOrMore : JsonConverter<string[]>
{
    public override string[] Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String ? [reader.GetString()!] : JsonSerializer.Deserialize<string[]>(ref reader, options)!;

    public override void Write(Utf8JsonWriter writer, string[] value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value, options);
}

/// <summary>"12.41-15.10", "10.40-" or "-10.40".</summary>
public static class BuildRange
{
    public static bool Holds(string? range, Version? build)
    {
        if (range is null || build is null)
        {
            return true;
        }

        var ends = range.Split('-');
        return (ends[0].Length == 0 || build >= Version.Parse(ends[0])) && (ends[1].Length == 0 || Short(build) <= Version.Parse(ends[1]));
    }

    public static string Text(string range)
    {
        var ends = range.Split('-');
        return ends[0] == ends[1] ? ends[0] : ends[1].Length == 0 ? $"{Name(ends[0])} and up" : ends[0].Length == 0 ? $"up to {ends[1]}" : $"{ends[0]} to {ends[1]}";
    }

    private static string Name(string version) => version.EndsWith(".0", StringComparison.Ordinal) ? version + "0" : version;

    /// <summary>9.40.1 still is 9.40.</summary>
    private static Version Short(Version version) => new(version.Major, version.Minor);
}
