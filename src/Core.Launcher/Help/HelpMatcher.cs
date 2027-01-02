using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Core.Launcher.Hosting.Builds;

namespace Core.Launcher;

/// <summary>
/// Finds the answer a typed question is about: both are cut down to their word stems, with slang, synonyms and typos
/// evened out, and compared by how rare the words they share are. No model, nothing leaves the PC.
/// </summary>
public sealed partial class HelpMatcher
{
    /// <summary>From here on he answers; from <see cref="Maybe"/> on he asks back.</summary>
    public const double Sure = 0.6;
    public const double Maybe = 0.34;

    /// <summary>Up to this many letters a word is one slip away from too many others.</summary>
    private const int ShortWord = 5;
    private const string ExitCode = "exitcode";

    private readonly HashSet<string> _skip;
    /// <summary>Words that alone say it is about Core or Fortnite: "vbucks" is, "install" isn't.</summary>
    private readonly HashSet<string> _own;
    /// <summary>Words that say nothing without the one beside them: "install" what?</summary>
    private readonly HashSet<string> _vague;
    /// <summary>Words of other things: "how do I play Minecraft" isn't for him.</summary>
    private readonly HashSet<string> _other;
    private readonly Dictionary<string, HashSet<string>> _all;
    /// <summary>The known words by length with a bit for each letter in them, so a typo is compared with few of them.</summary>
    private readonly Dictionary<int, List<(string Word, uint Letters)>> _byLength = [];
    /// <summary>By their first word, the longest first.</summary>
    private readonly Dictionary<string, List<(string[] From, string[] To)>> _swap;
    private readonly List<(string[] From, string[] To)> _short;
    private readonly List<(string Id, string Pattern)> _whole;
    private readonly Dictionary<string, string> _same = [];
    private readonly HashSet<string> _known = [];
    private readonly Dictionary<string, double> _weight = [];
    private readonly List<(string Id, HashSet<string> Words)> _phrases = [];
    private readonly double _unknownWeight;

    /// <param name="phrases">The id of an answer and one way to ask for it, any number per id.</param>
    public HelpMatcher(HelpData data, IEnumerable<(string Id, string Phrase)> phrases)
    {
        _skip = [.. data.Skip.Split(' ')];
        _swap = data.Swap.Select(pair => (Split(pair.Key), Split(pair.Value))).GroupBy(pair => pair.Item1[0])
            .ToDictionary(pairs => pairs.Key, pairs => pairs.OrderByDescending(pair => pair.Item1.Length).ToList());
        _short = [.. data.Short.Select(pair => (pair.Key.Split(' '), Split(pair.Value))).OrderByDescending(pair => pair.Item1.Length)];
        _whole = [.. data.Answers.SelectMany(entry => (entry.Whole ?? []).Select(pattern => (entry.Id, $"^(?:{pattern})$")))];
        _known.UnionWith(_whole.SelectMany(whole => Word().Matches(whole.Pattern).Select(word => word.Value)));
        foreach (var group in data.Same)
        {
            foreach (var word in group)
            {
                _known.Add(word);
                _same[word] = Stem(group[0]);
            }
        }

        // A listed word beats another one's stem: "help" isn't "helped".
        foreach (var (word, first) in _same.ToList())
        {
            _same.TryAdd(Stem(word), first);
        }

        foreach (var word in _skip.Concat(data.Other.Split(' ')).Concat(_swap.Values.SelectMany(pairs => pairs).SelectMany(pair => pair.From.Concat(pair.To))))
        {
            _known.Add(word);
        }

        var all = phrases.ToList();
        foreach (var word in all.SelectMany(phrase => Split(phrase.Phrase)))
        {
            _known.Add(word);
        }

        foreach (var word in _known.Where(word => word.Length >= 4))
        {
            if (!_byLength.TryGetValue(word.Length, out var words))
            {
                _byLength[word.Length] = words = [];
            }

            words.Add((word, Letters(word)));
        }

        _own = [.. data.Own.Split(' ').Select(Even)];
        _other = [.. data.Other.Split(' ').Select(Even)];
        _vague = [.. data.Vague.Split(' ').Select(Even)];
        foreach (var (id, phrase) in all)
        {
            var words = Words(phrase);
            if (words.Count > 0)
            {
                _phrases.Add((id, words));
            }
        }

        var answers = _phrases.GroupBy(phrase => phrase.Id).ToList();
        _all = answers.ToDictionary(answer => answer.Key, answer => answer.SelectMany(phrase => phrase.Words).ToHashSet());
        foreach (var word in answers.SelectMany(answer => answer.SelectMany(phrase => phrase.Words).Distinct()).CountBy(word => word))
        {
            _weight[word.Key] = Math.Log(1 + (double)answers.Count / word.Value);
        }

        _unknownWeight = _weight.Values.Average() * 0.7;
    }

    /// <summary>The answers' ids by how well they fit, best first, 0 to 1.</summary>
    public IReadOnlyList<(string Id, double Score)> Find(string question)
    {
        var guessed = new HashSet<string>();
        var asked = Words(question, guessed);
        if (asked.Count == 0)
        {
            return [];
        }

        var strangers = asked.Where(word => !_weight.ContainsKey(word)).ToHashSet();
        var owned = asked.Where(word => _own.Contains(word) && !guessed.Contains(word)).ToHashSet();
        var cheat = asked.Contains(Even("cheat"));
        var broken = asked.Contains(Even("broken")) || asked.Contains(Even("crash"));
        return [.. _phrases.Select(phrase => (phrase.Id, Score: Score(phrase.Words)))
            .Concat(owned.Count > 0 ? _all.Select(answer => (Id: answer.Key, Score: Loose(answer.Value))) : [])
            .Where(hit => hit.Score > 0)
            // "No bots are spawning" is no wish for a cheat that spawns one.
            .Select(hit => !cheat && (broken || hit.Score < 0.85) && hit.Id.StartsWith("cheat.", StringComparison.Ordinal) ? (hit.Id, Score: hit.Score * (broken ? 0.7 : 0.92)) : hit)
            .GroupBy(hit => hit.Id)
            .Select(hits => (Id: hits.Key, Score: hits.Max(hit => hit.Score)))
            .OrderByDescending(hit => hit.Score)];

        double Score(HashSet<string> phrase)
        {
            var shared = phrase.Where(asked.Contains).ToList();
            var about = shared.Any(owned.Contains);
            // "How do I cook rice" is about something else: a short word taken for a typo needs another word beside it,
            // and what he understands has to be more than what he doesn't. With a word only Core has in it he may miss more.
            var strange = strangers.Count + guessed.Count(word => !phrase.Contains(word) && !strangers.Contains(word));
            if (shared.All(guessed.Contains) || strange >= shared.Count * (about ? 3 : 1) || shared.Count * (about ? 3 : 2) < asked.Count)
            {
                return 0;
            }

            if (!about && asked.Any(word => _other.Contains(word) && (shared.Count == 1 || !phrase.Contains(word))))
            {
                return 0;
            }

            var score = shared.Sum(Weight) / (0.5 * phrase.Sum(Weight) + 0.5 * Total(phrase, about));
            // All of a phrase is in the question: "bots" before "bots on my team".
            if (shared.Count == phrase.Count && score < 0.95)
            {
                score += 0.05;
            }

            // "Install Windows" shares a word with "install Core", and that's all.
            return shared.Count < asked.Count && shared.All(_vague.Contains) ? Math.Min(score, Sure - 0.01) : score * Missed(phrase);
        }

        // All the words of an answer's phrases together: a long sentence mixes several of them.
        double Loose(HashSet<string> all)
        {
            var shared = asked.Where(all.Contains).ToList();
            return shared.Count >= 2 && shared.Any(owned.Contains) && !shared.All(guessed.Contains) ? 0.8 * shared.Sum(Weight) / Total(all, true) * Missed(all) : 0;
        }

        double Total(HashSet<string> with, bool about) => asked.Sum(word => about && !with.Contains(word) && (strangers.Contains(word) || IsSeason(word)) ? Weight(word) * 0.4 : Weight(word));

        // The word the question is about isn't in the answer: "the combine won't start" isn't "it won't start".
        double Missed(HashSet<string> with) => owned.Any(word => !with.Contains(word) && !IsSeason(word)) ? 0.75 : 1;

        static bool IsSeason(string word) => word.StartsWith("season", StringComparison.Ordinal);
    }

    /// <summary>What a question he can't answer comes closest to, best first: a third of what it says, at least.</summary>
    public IReadOnlyList<(string Id, double Score)> Near(string question)
    {
        var guessed = new HashSet<string>();
        var asked = Words(question, guessed);
        asked.ExceptWith(guessed);
        var total = asked.Sum(Weight);
        return [.. _phrases.Select(phrase => (phrase.Id, Score: phrase.Words.Where(asked.Contains).Sum(Weight) / (total + 0.2 * phrase.Words.Sum(Weight))))
            .Where(hit => hit.Score >= 0.3).GroupBy(hit => hit.Id).Select(hits => (hits.Key, hits.Max(hit => hit.Score))).OrderByDescending(hit => hit.Item2)];
    }

    /// <summary>Whether no word in it says what it is about: "does 14.60 work?".</summary>
    public bool IsBare(string question) => !Swap([.. Split(question).Select(Spell)], first => _swap.GetValueOrDefault(first) ?? []).Any(word => !_skip.Contains(word) && !word.All(char.IsDigit) && !IsBuild(word));

    /// <summary>The builds a question names, as Core counts them: "12.41", "v7.4" (7.40), "4.5".</summary>
    public static IReadOnlyList<Version> Builds(string question) =>
        [.. Build().Matches(question).Select(match => AsCounted(match.Groups[1].Value)).Where(build => build.Major is >= 1 and <= 40).Distinct()];

    public static string WithoutBuilds(string question) => Build().Replace(question, " ");

    /// <summary>From Season 5 on the second number has two digits, so 7.4 is 7.40 and 7.01 is not. Before it 4.5 is 4.5, and who types 4.50 means that one.</summary>
    private static Version AsCounted(string typed)
    {
        var parts = typed.Split('.');
        var (major, minor) = (int.Parse(parts[0]), int.Parse(parts[1]));
        if (major >= 5 && parts[1].Length == 1)
        {
            minor *= 10;
        }
        else if (parts[1].Length == 2 && parts[1][1] == '0' && (major is >= 2 and < 5 || major == 1 && minor > 11))
        {
            minor /= 10;
        }

        // 4.5.0 is 4.5, but there is a 4.4.0.
        return parts.Length > 2 && new Version(major, minor, int.Parse(parts[2])) is var exact && (exact.Build > 0 || KnownBuilds.SupportOf(exact) != BuildSupport.Unsupported) ? exact : new Version(major, minor);
    }

    private static bool IsBuild(string word) => Build().IsMatch(word);

    /// <summary>The answer to a sentence as a whole, for the ones made of small words only, or null.</summary>
    public string? Whole(string question)
    {
        var typed = Split(question).Select(Spell).ToList();
        var words = Swap([.. typed], first => _short.Where(pair => pair.From[0] == first));
        // "hey" alone is a greeting, before a question it says nothing.
        var plain = string.Join(' ', words.Count > 0 ? words : typed);
        return _whole.FirstOrDefault(whole => Regex.IsMatch(plain, whole.Pattern)).Id;
    }

    /// <summary>Whether every word of <paramref name="name"/> is in the question.</summary>
    public bool Names(string question, string name)
    {
        var words = Words(name);
        return words.Count > 0 && words.IsSubsetOf(Words(question));
    }

    private double Weight(string word) => _weight.GetValueOrDefault(word, _unknownWeight);

    /// <summary>The words that say something, evened out.</summary>
    /// <param name="guessed">Gets the ones that are only a guess: short words that were no known ones.</param>
    internal HashSet<string> Words(string text, HashSet<string>? guessed = null)
    {
        // Exit codes with an answer of their own are known words; any other one still says that it is one.
        var typed = Split(text).Select(word => word.StartsWith("0x", StringComparison.Ordinal) && !_known.Contains(word) && _known.Contains(ExitCode) ? ExitCode : word).ToArray();
        var spelled = typed.Select(Spell).ToList();
        var guesses = spelled.Where((word, at) => word != typed[at] && typed[at].Length <= ShortWord).Select(Even).ToList();
        var words = Swap(spelled, first => _swap.GetValueOrDefault(first) ?? []);
        var kept = words.Where(word => !_skip.Contains(word) && !word.All(char.IsDigit) && (_known.Contains(word) || (!IsBuild(word) && word.Length > 2 && !char.IsDigit(word[0])))).ToList();
        if (Builds(text).Count > 1 || Season().Matches(text).Select(season => season.Groups[1].Value).Distinct().Count() > 1)
        {
            kept.AddRange(["two", "build"]);
        }

        // "how are you" and the like are only small words: then those count.
        HashSet<string> all = [.. (kept.Count > 0 ? kept : words).Select(Even)];
        guessed?.UnionWith(guesses.Where(all.Contains));
        return all;
    }

    /// <summary>One word for all its synonyms and endings.</summary>
    private string Even(string word) => _same.GetValueOrDefault(word) ?? _same.GetValueOrDefault(Stem(word)) ?? Stem(word);

    /// <param name="swaps">What may start with a word, the longest first.</param>
    private static List<string> Swap(List<string> words, Func<string, IEnumerable<(string[] From, string[] To)>> swaps)
    {
        for (var at = 0; at < words.Count; ++at)
        {
            foreach (var (from, to) in swaps(words[at]))
            {
                if (at + from.Length <= words.Count && !from.Where((word, index) => words[at + index] != word).Any())
                {
                    words.RemoveRange(at, from.Length);
                    words.InsertRange(at, to);
                    at += to.Length - 1;
                    break;
                }
            }
        }

        return words;
    }

    /// <summary>Lower case, no accents or apostrophes, letters drawn out ("pleeease") shortened; "14.60" stays one word.</summary>
    private static string[] Split(string text)
    {
        var plain = new StringBuilder();
        foreach (var letter in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(letter) == UnicodeCategory.NonSpacingMark || letter is '\'' or '’' or '`')
            {
                continue;
            }

            var keep = char.IsLetterOrDigit(letter) || (letter == '.' && plain.Length > 0 && char.IsDigit(plain[^1]));
            if (keep && char.IsLetter(letter) && plain.Length > 1 && plain[^1] == letter && plain[^2] == letter)
            {
                continue;
            }

            plain.Append(keep ? letter : ' ');
        }

        return [.. plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => word.TrimEnd('.')).Where(word => word.Length > 0)];
    }

    /// <summary>The known word a typo was meant to be, or the word itself.</summary>
    private string Spell(string word)
    {
        if (word.Length < 4 || _known.Contains(word) || _known.Contains(Stem(word)) || char.IsDigit(word[0]))
        {
            return word;
        }

        var best = word;
        var least = word.Length >= 8 ? 2.5 : 1.5;
        var letters = Letters(word);
        // Short words are too close to each other: "team" is no typo of "tea".
        foreach (var (known, others) in Enumerable.Range(word.Length - 2, 5).SelectMany(length => _byLength.GetValueOrDefault(length) ?? []))
        {
            // One slip changes two letters of the set at most.
            if (BitOperations.PopCount(letters ^ others) > 4)
            {
                continue;
            }

            var distance = Distance(word, known) + (word[0] == known[0] ? 0 : 0.6) + (_skip.Contains(known) ? 0.2 : 0)
                // A letter left out is more common than a wrong one: "loding" is "loading", not "losing".
                - (known.Length > word.Length ? 0.1 : 0);
            if (distance < least)
            {
                (best, least) = (known, distance);
            }
        }

        return best;
    }

    private static uint Letters(string word) => word.Aggregate(0u, (letters, letter) => letters | 1u << (letter % 32));

    /// <summary>Letters to add, leave out, change or swap with their neighbour.</summary>
    internal static int Distance(string a, string b)
    {
        var rows = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; ++i)
        {
            for (var j = 0; j <= b.Length; ++j)
            {
                rows[i, j] = i == 0 ? j : j == 0 ? i
                    : Math.Min(Math.Min(rows[i - 1, j], rows[i, j - 1]) + 1, rows[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    rows[i, j] = Math.Min(rows[i, j], rows[i - 2, j - 2] + 1);
                }
            }
        }

        return rows[a.Length, b.Length];
    }

    internal static string Stem(string word)
    {
        foreach (var end in (string[])["ings", "ing", "ers", "er", "ed", "ly", "es", "s"])
        {
            if (word.Length >= end.Length + 3 && word.EndsWith(end, StringComparison.Ordinal) && !word.EndsWith("ss", StringComparison.Ordinal))
            {
                word = word[..^end.Length];
                if (end != "s" && word[^1] == word[^2] && word[^1] is not ('l' or 's'))
                {
                    word = word[..^1];
                }

                break;
            }
        }

        return word.Length > 3 && word[^1] == 'e' ? word[..^1] : word;
    }

    [GeneratedRegex(@"(?<![\w.])v?(\d{1,2}\.\d{1,2}(?:\.\d)?)(?![\w])(?!\.\d)", RegexOptions.IgnoreCase)]
    private static partial Regex Build();

    [GeneratedRegex(@"\b(?:season|chapter \d season) ?(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex Season();

    [GeneratedRegex("[a-z]{4,}")]
    private static partial Regex Word();
}
