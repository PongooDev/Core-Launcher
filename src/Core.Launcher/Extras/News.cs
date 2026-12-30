using System.IO;
using System.Reflection;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// What's new, shown once after an update: at most three short lines for a version, from Assets/News.txt inside the exe. A version
/// without lines there (a small fix) shows nothing.
/// </summary>
/// <param name="Version">The version the lines are about.</param>
public sealed record News(Version Version, IReadOnlyList<string> Lines)
{
    public const int MaxLines = 3;

    /// <summary>The newest lines this version of the launcher has and the player hasn't seen, or null.</summary>
    public static News? Unseen(LookStore look, Version running) => Unseen(look, running, Parse(Read()));

    internal static News? Unseen(LookStore look, Version running, IReadOnlyList<News> all)
    {
        var current = Plain(running);
        // The very first start has the intro and the tour, which show all of it.
        if (look.Current.NewsSeen.Length == 0 && !look.Current.TourSeen)
        {
            Seen(look, current);
            return null;
        }

        var seen = Version.TryParse(look.Current.NewsSeen, out var last) ? last : new Version(0, 0, 0);
        return all.Where(news => news.Version > seen && news.Version <= current).MaxBy(news => news.Version);
    }

    /// <summary>Doesn't show anything up to the running version again.</summary>
    public static void Seen(LookStore look, Version running) => look.Change(settings => settings.NewsSeen = Plain(running).ToString());

    /// <summary>A version on a line of its own, then its lines. Lines starting with # are notes for us.</summary>
    internal static IReadOnlyList<News> Parse(string text)
    {
        var all = new List<News>();
        Version? version = null;
        var lines = new List<string>();
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#').Append("0.0.0"))
        {
            if (Version.TryParse(line, out var next))
            {
                if (version is not null && lines.Count > 0)
                {
                    all.Add(new News(version, [.. lines.Take(MaxLines)]));
                }

                (version, lines) = (Plain(next), []);
            }
            else
            {
                lines.Add(line);
            }
        }

        return all;
    }

    internal static string Read()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("News.txt");
        return stream is null ? "" : new StreamReader(stream).ReadToEnd();
    }

    private static Version Plain(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));
}
