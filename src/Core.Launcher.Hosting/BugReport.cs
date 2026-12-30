using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting;

/// <summary>What a report is about, as a player would say it. It decides the repository, so that nobody has to know which there are.</summary>
public enum ReportAbout
{
    Game,
    Backend,
    Launcher,
    Idea,
}

/// <summary>What the launcher knows and a report needs: versions, never a name, an address or a path.</summary>
/// <param name="Build">"14.60"; null for a build Core doesn't know.</param>
/// <param name="Mode">As the forms name it; null when it isn't certain.</param>
public sealed record ReportFacts(string Launcher, string? Build = null, int Changelist = 0, string? Core = null, string? Backend = null, string? Mode = null)
{
    public static ReportFacts Of(LauncherHost host)
    {
        var build = host.Settings.FindSelectedBuild();
        var backend = host.Backend.Status;
        return new ReportFacts(
            $"v{host.Updater.Current.ToString(3)}",
            build is null ? null : KnownBuilds.VersionOf(build.Changelist),
            build?.Changelist ?? 0,
            host.Settings.Dlls.Source == DllSource.Local ? "own DLLs" : host.Dlls.ReleaseTag,
            backend?.Version is not { } version ? null : backend.Commit is { Length: > 0 } commit ? $"{version} ({commit})" : version,
            build is not null && KnownBuilds.IsKnown(build.Changelist) && !KnownBuilds.HasBattleRoyale(build.Changelist) ? "Save the World" : null);
    }

    public string Versions => string.Join(" · ", new[]
    {
        Build is not null ? $"Fortnite {Build}" : Changelist > 0 ? $"Fortnite CL-{Changelist}" : null,
        $"Core Launcher {Launcher}",
        Core is null ? null : $"Core {Core}",
        Backend is null ? null : $"Core-Backend {Backend}",
    }.OfType<string>());
}

/// <param name="Cut">The player's text was too long for a link, so its end is missing in it.</param>
public sealed record ReportLink(string Url, bool Cut);

/// <summary>
/// The address of the right GitHub form with its boxes filled in. GitHub fills an issue form from the query, by the ids of its
/// boxes; a choice of a dropdown has to have its exact text. BugReportTests checks both against copies of the forms.
/// </summary>
public static partial class BugReport
{
    public const string GameRepository = "PongooDev/CoreV2";
    public const string BackendRepository = "PongooDev/Core-Backend";

    /// <summary>Windows opens a link of up to 2083 characters.</summary>
    public const int MaxLink = 2000;

    internal const string OtherBuild = "Other (say which below)";
    private const int MaxTitle = 80;
    private const int MaxSearchWords = 4;

    private static readonly HashSet<string> Plain = new(StringComparer.OrdinalIgnoreCase)
    {
        "about", "after", "again", "also", "always", "another", "because", "been", "before", "being", "broken", "cannot", "cant", "could", "does", "doesn", "doesnt", "doing", "dont", "every", "from",
        "game", "have", "here", "into", "isnt", "just", "like", "make", "more", "nothing", "only", "please", "says", "should", "some", "something", "sometimes", "still", "that", "their", "them", "then",
        "there", "they", "thing", "this", "very", "wasnt", "were", "what", "when", "where", "which", "while", "will", "with", "without", "wont", "work", "working", "works", "would", "your",
    };

    public static string RepositoryOf(ReportAbout about) => about switch
    {
        ReportAbout.Backend => BackendRepository,
        ReportAbout.Launcher => LauncherUpdater.Repository,
        // The launcher has no form for ideas, and Core's takes any.
        _ => GameRepository,
    };

    /// <param name="zip">The name of the packed logs, so that the form's Logs box says what belongs in it.</param>
    public static ReportLink Link(ReportAbout about, string words, ReportFacts facts, LogRedactor redactor, string? zip = null)
    {
        var text = Clean(words, redactor);
        var fields = new List<(string Id, string? Value)>
        {
            ("template", about == ReportAbout.Idea ? "suggestion.yml" : "bug_report.yml"),
            ("title", Title(about == ReportAbout.Idea ? null : facts.Build, text)),
        };
        switch (about)
        {
            case ReportAbout.Game or ReportAbout.Backend:
                fields.Add(("build", facts.Build ?? (facts.Changelist > 0 ? OtherBuild : null)));
                fields.Add(("mode", facts.Mode));
                break;
            case ReportAbout.Launcher:
                fields.Add(("version", facts.Launcher));
                fields.Add(("build", facts.Build));
                break;
            default:
                fields.Add(("build", facts.Build));
                break;
        }

        if (about != ReportAbout.Idea && zip is not null)
        {
            fields.Add(("logs", $"NOT ATTACHED YET: drag the file {zip} into this box before you send the report"));
        }

        var url = new StringBuilder($"https://github.com/{RepositoryOf(about)}/issues/new?");
        url.AppendJoin('&', fields.Where(field => !string.IsNullOrEmpty(field.Value)).Select(field => $"{field.Id}={Uri.EscapeDataString(field.Value!)}"));
        url.Append(about == ReportAbout.Idea ? "&idea=" : "&what=");
        var end = about == ReportAbout.Idea ? "" : Uri.EscapeDataString($"\n\n{Clean(facts.Versions, redactor)}");
        var said = Fit(text, MaxLink - url.Length - end.Length);
        return new ReportLink(url.Append(said).Append(end).ToString(), said.Length < Uri.EscapeDataString(text).Length);
    }

    /// <summary>The open issues with any of the words that say something.</summary>
    public static string Known(ReportAbout about, string words, LogRedactor redactor)
    {
        var search = string.Join(" OR ", Words().Matches(Placeholder().Replace(Clean(words, redactor), " ")).Select(match => match.Value.ToLowerInvariant())
            .Where(word => word.Length <= 30 && !Plain.Contains(word.Replace("'", "", StringComparison.Ordinal)))
            .Distinct().OrderByDescending(word => word.Length).Take(MaxSearchWords));
        return $"https://github.com/{RepositoryOf(about)}/issues?q={Uri.EscapeDataString($"is:issue is:open {(search.Length > 0 ? $"({search})" : "")}".TrimEnd())}";
    }

    /// <summary>The report as a message, for the Discord.</summary>
    public static string Details(ReportAbout about, string words, ReportFacts facts, LogRedactor redactor) =>
        $"{Name(about)}: {Clean(words, redactor)}{Environment.NewLine}{Clean(facts.Versions, redactor)}";

    public static string Name(ReportAbout about) => about switch
    {
        ReportAbout.Game => "In a match",
        ReportAbout.Backend => "Login, lobby or shop",
        ReportAbout.Launcher => "This launcher",
        _ => "An idea",
    };

    /// <summary>What the player wrote, or the launcher's own message, without what mustn't be in public.</summary>
    internal static string Clean(string words, LogRedactor redactor) =>
        Path().Replace(redactor.Clean(string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))), "[folder]");

    private static string Title(string? build, string text)
    {
        var title = build is null ? text : $"{build}: {text}";
        if (title.Length <= MaxTitle)
        {
            return title;
        }

        var end = title.LastIndexOf(' ', MaxTitle);
        end = end > MaxTitle / 2 ? end : MaxTitle;
        return $"{title[..(char.IsLowSurrogate(title[end]) ? end - 1 : end)].TrimEnd()}…";
    }

    /// <summary>As much of <paramref name="text"/> as fits into <paramref name="room"/> once it is escaped, whole characters only.</summary>
    private static string Fit(string text, int room)
    {
        var escaped = Uri.EscapeDataString(text);
        if (escaped.Length <= room)
        {
            return escaped;
        }

        var more = Uri.EscapeDataString("…");
        var fits = new StringBuilder();
        for (var parts = StringInfo.GetTextElementEnumerator(text); parts.MoveNext();)
        {
            var part = Uri.EscapeDataString(parts.GetTextElement());
            if (fits.Length + part.Length + more.Length > room)
            {
                break;
            }

            fits.Append(part);
        }

        return fits.Append(more).ToString();
    }

    // "C:\Games\My Fortnite\x.exe" and "\\pc\share\x": folders may have spaces, what stands last ends at one.
    [GeneratedRegex("""(?:\b[A-Za-z]:[\\/]|\\\\)(?:[^\\/:*?"<>|\r\n]+[\\/]+)*[^\\/:*?"<>|\s,;]*""", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Path();

    [GeneratedRegex(@"\[[^\]]*\]", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\p{L}[\p{L}\p{N}']{3,}", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Words();
}
