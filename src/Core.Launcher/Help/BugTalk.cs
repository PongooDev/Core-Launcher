using System.Text.RegularExpressions;
using Core.Launcher.Hosting;

namespace Core.Launcher;

/// <summary>Whether somebody tells of a bug: "the pump doesnt reload". "How do I reload" asks something, and "my bike is broken" isn't about Fortnite.</summary>
public sealed partial class BugTalk(BugWords words)
{
    /// <summary>Fewer words tell nobody what happened.</summary>
    private const int FewestWords = 3;

    private readonly HashSet<string> _broken = [.. words.Broken.Split(' ')];
    private readonly (ReportAbout About, HashSet<string> Words)[] _parts =
        [(ReportAbout.Launcher, [.. words.Launcher.Split(' ')]), (ReportAbout.Backend, [.. words.Backend.Split(' ')]), (ReportAbout.Game, [.. words.Game.Split(' ')])];

    /// <summary>What it is about, or null when it is no bug's description.</summary>
    public ReportAbout? About(string said)
    {
        if (Asks().IsMatch(said))
        {
            return null;
        }

        var typed = Word().Matches(said.ToLowerInvariant().Replace("'", "", StringComparison.Ordinal).Replace("\u2019", "", StringComparison.Ordinal)).Select(word => word.Value).ToList();
        return typed.Count < FewestWords || !typed.Any(_broken.Contains) ? null
            : _parts.Where(part => typed.Any(part.Words.Contains)).Select(part => (ReportAbout?)part.About).FirstOrDefault();
    }

    [GeneratedRegex(@"^\s*(?:how|where|when|what|whats|who|which|can|could|do|does|is|are|should|will)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Asks();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();
}
