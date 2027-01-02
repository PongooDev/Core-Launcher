using System.Text.RegularExpressions;
using Core.Launcher.Hosting.Builds;

namespace Core.Launcher;

/// <summary>Questions about a version, a season or a CL itself: "4.5", "season 4 work?", "which season is 9.10", "CL-4159770".</summary>
public sealed partial class CoreyHelp
{
    /// <summary>Words that leave a question with a build in it a question about that build and nothing else.</summary>
    private static readonly HashSet<string> Small = [.. ("a an the i im u you we it its is are r am was were be do does did can could will would should if in on for of to too and or also but so then with this that here there now yet still "
        + "already about any all both either really actually exactly fully even please pls plz plss hey hi yo ok okay bro bruh man dude corey core fortnite fn game launcher version versions versons build builds patch update season seasons chapter ch cl v "
        + "work works working worked support supports supported play plays playable playing run runs running host hosting good available ready done finished compatible possible allowed own meant mean said say saying tell me my what whats wat which when whens").Split(' ')];

    private static readonly string[] Works = ["work", "works", "working", "support", "supports", "supported", "play", "playable", "run", "runs", "host", "available", "ready", "done", "finished", "compatible", "possible"];
    private static readonly string[] Latest = ["newest", "latest", "highest", "last", "recent", "most", "current", "furthest", "far", "how", "up"];
    private static readonly string[] Oldest = ["oldest", "earliest", "lowest", "first"];

    private async Task<HelpAnswer?> AboutABuildAsync(string question, CancellationToken cancel)
    {
        var builds = HelpMatcher.Builds(question);
        _asked = builds.Count == 1 ? builds[0] : null;
        var bare = builds.Count > 0 && _matcher.Value.IsBare(question);
        // "And on 15.20?" is the last topic again.
        if (bare && builds.Count == 1 && _topic is { } topic && (FollowUp().IsMatch(question) || OnBuild().IsMatch(question)))
        {
            return await AnswerAsync(topic.Id, question, cancel);
        }

        var text = AskedAbout().Replace(question.ToLowerInvariant().Replace("'", "").Replace("’", ""), " ");
        var changelists = Changelist().Matches(text).Select(match => int.Parse(match.Groups[1].Value)).Distinct().ToList();
        var seasons = Seasons(text);
        var words = Word().Matches(Changelist().Replace(NamedSeason().Replace(HelpMatcher.WithoutBuilds(text), " "), " ")).Select(word => word.Value).ToList();
        bool Only(params string[] more) => words.All(word => Small.Contains(word) || more.Contains(word) || int.TryParse(word, out _) && seasons.Count > 0);
        var works = words.Any(Works.Contains);

        if (changelists is [var changelist] && Only())
        {
            return About("samecl", ByChangelist(changelist, question));
        }

        if (builds.Count == 0 && seasons.Count == 0 && words.Any(word => word is "version" or "build" or "patch" or "season") && Only([.. Latest, .. Oldest]))
        {
            if (words.Any(word => word is "newest" or "latest" or "highest"))
            {
                return About("versions", new HelpAnswer(NewestText(), Buttons(["ask:versions", "ask:newbuilds"], question), Check: true));
            }

            if (words.Any(Oldest.Contains))
            {
                return About("versions", new HelpAnswer($"{KnownBuilds.All.First().Version}. That's as far back as we go.", Buttons(["ask:versions", "ask:season1"], question), Check: true));
            }
        }

        if (builds.Count == 1 && changelists.Count == 0 && seasons.Count == 0)
        {
            if (Only("where", "how", "get", "download", "find", "link", "got", "have", "from", "anyone") && words.Any(word => word is "get" or "download" or "find" or "link"))
            {
                return await AnswerAsync("getbuild", question, cancel);
            }

            if (Only("how", "add", "install", "import", "put", "set", "up") && words.Any(word => word is "add" or "install" or "import"))
            {
                return await AnswerAsync("build", question, cancel);
            }

            var which = words.Any(word => word is "season" or "chapter") && !works || WhatIs().IsMatch(question) || words.Contains("when") && words.Any(word => word is "come" or "out" or "release" or "released");
            if (which && Only("come", "out", "release", "released", "from") && KnownBuilds.SupportOf(builds[0]) == BuildSupport.Full
                && _entries.GetValueOrDefault("season" + Wardrobe.SeasonOf(builds[0])) is { } season)
            {
                var answer = await AnswerAsync(season.Id, question, cancel);
                return answer with { Text = $"{Name(builds[0])} is {SeasonName(Wardrobe.SeasonOf(builds[0]))}. {answer.Text}" };
            }

            return Only() || bare ? await AnswerAsync("versions", question, cancel) : null;
        }

        if (builds.Count > 1 && seasons.Count == 0 && (bare || Only()))
        {
            return works && !Together().IsMatch(text) ? About("versions", new HelpAnswer(string.Join(" ", builds.Select(InShort)), Buttons(["ask:versions"], question), Check: true))
                : await AnswerAsync("samebuild", question, cancel);
        }

        // Without a word about working it is about what the season has, which has answers of its own.
        return builds.Count == 0 && seasons is [var number] && Only() && (works && !words.Contains("when") || !NamedSeason().IsMatch(text) || _topic?.Id == "versions" && FollowUp().IsMatch(question)) && SeasonSupport(number, question) is { } known
            ? About("versions", known) : null;
    }

    private HelpAnswer About(string id, HelpAnswer answer)
    {
        Answered.Add(id);
        (_topic, _steps) = (_entries[id], 0);
        return answer;
    }

    /// <summary>The seasons named, counted on from Chapter 1: Chapter 2 Season 6 is 16. A number alone is a season too: "16", "does 12 work".</summary>
    private static List<int> Seasons(string text)
    {
        var found = NamedSeason().Matches(text).Select(match =>
        {
            var season = match.Groups["s"].Value is "x" or "ten" ? 10 : int.Parse(match.Groups["s"].Value);
            return match.Groups["c"].Value switch { "" or "1" => season, "2" => 10 + season, _ => 0 };
        }).Distinct().ToList();
        return found.Count == 0 && BareNumber().Match(text) is { Success: true } bare ? [int.Parse(bare.Groups[1].Value)] : found;
    }

    private static string SeasonName(int season) => season switch { 10 => "Chapter 1 Season X", > 10 => $"Chapter 2 Season {season - 10}", _ => $"Chapter 1 Season {season}" };

    private HelpAnswer? SeasonSupport(int season, string question)
    {
        var builds = KnownBuilds.All.Where(build => Wardrobe.SeasonOf(Version.Parse(build.Version)) == season).ToList();
        string[] full = [.. builds.Where(build => build.Support == BuildSupport.Full).Select(build => build.Version).Distinct()];
        string[] soon = [.. builds.Where(build => build.Support == BuildSupport.InProgress).Select(build => build.Version).Distinct()];
        if (builds.Count == 0)
        {
            return null;
        }

        var later = soon.Length > 0 ? $"{List(soon)} {(soon.Length > 1 ? "are" : "is")} in development right now." : "";
        return new HelpAnswer(full.Length == 0 ? $"Not fully. {SeasonName(season)} has just been started: {later}"
            : $"Yes, {SeasonName(season)} works: {(full.Length > 2 ? $"{full[0]} to {full[^1]}" : List(full))}.{(later.Length > 0 ? " " + later : "")}",
            Buttons([$"ask:season{season}", "ask:build", "ask:getbuild"], question), Check: true);
    }

    private static string NewestText()
    {
        var full = KnownBuilds.All.Last(build => build.Support == BuildSupport.Full).Version;
        return KnownBuilds.InProgressNames is { Length: > 0 } soon ? $"{full} is the newest one that's supported. {soon.Replace("Fortnite ", "")} is in development right now." : $"{full} is the newest one that's supported.";
    }

    private HelpAnswer ByChangelist(int changelist, string question) => KnownBuilds.VersionOf(changelist) is { } version
        ? new HelpAnswer($"CL-{changelist} is {version}{(KnownBuilds.SupportOf(changelist) == BuildSupport.Full ? ", and it's supported." : ". It's in development right now.")}", Buttons(["ask:build", "ask:getbuild"], question), Check: true)
        : new HelpAnswer($"I don't know CL-{changelist}, and a build Core doesn't know gets no servers. Check the number under Settings, Builds.", Buttons(["settings:0", "ask:versions"], question), Check: true);

    /// <summary>Whether the build in the question works, instead of the whole list.</summary>
    private HelpAnswer Supported(Version build, HelpEntry entry, string question)
    {
        var names = KnownBuilds.VersionsOf(build);
        var typo = NoSuch().Match(question) is { Success: true } wrong ? $"There's no {wrong.Value}, so I take it you mean {Name(build)}. " : "";
        return KnownBuilds.SupportOf(build) switch
        {
            BuildSupport.Full => new HelpAnswer(typo + (typo.Length > 0 ? "That one is supported." : names.Count > 1 ? $"Yes, {List(names)} are supported." : $"Yes, {names[0]} is supported."), Buttons(["ask:build", "ask:getbuild"], question), Check: true),
            BuildSupport.InProgress => new HelpAnswer($"{names[0]} is in development right now. You can try it, but parts of it won't work yet.", Buttons(["ask:build", "ask:newbuilds"], question), Check: true),
            _ when build > KnownBuilds.Newest => new HelpAnswer($"No, {Name(build)} is newer than what we're at. {NewestText()}", Buttons(["ask:versions", "ask:newbuilds"], question), Check: true),
            _ when _entries["missingbuilds"].Also!.Contains(Name(build)) => new HelpAnswer($"No, {Name(build)} is one Core skips. {Closest(build)}", Buttons(["ask:missingbuilds", "ask:versions"], question), Check: true),
            _ => new HelpAnswer($"No, not {Name(build)}. {Closest(build)}", Buttons(["ask:versions", "settings:0"], question), Check: true),
        };
    }

    private static string InShort(Version build) => KnownBuilds.SupportOf(build) switch
    {
        BuildSupport.Full => $"{Name(build)} is supported.",
        BuildSupport.InProgress => $"{Name(build)} is in development.",
        _ => $"{Name(build)} isn't supported.",
    };

    private static string Closest(Version build)
    {
        var full = KnownBuilds.All.Where(known => known.Support == BuildSupport.Full).ToList();
        string?[] near = [full.LastOrDefault(known => Version.Parse(known.Version) < build).Version, full.FirstOrDefault(known => Version.Parse(known.Version) > build).Version];
        string[] there = [.. near.OfType<string>()];
        return $"The closest that {(there.Length > 1 ? "work are" : "works is")} {List(there)}.";
    }

    private static string List(IReadOnlyList<string> names) => names.Count < 2 ? string.Concat(names) : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

    /// <summary>As Core writes it, and "4.3" or "15.40" for one it doesn't have: the second number got two digits with Season 5.</summary>
    private static string Name(Version build) => KnownBuilds.VersionsOf(build) is [var known] ? known
        : build.Build > 0 ? build.ToString() : build.Major < 5 ? $"{build.Major}.{build.Minor}" : $"{build.Major}.{build.Minor:00}";

    [GeneratedRegex(@"\bcl[\s#:-]*(?=\d)")]
    private static partial Regex AskedAbout();

    [GeneratedRegex(@"(?<![\d.])(\d{7,8})(?![\d.])")]
    private static partial Regex Changelist();

    [GeneratedRegex(@"\b(?:c|ch|chap|chapter)\s*(?<c>\d)[\s,]*(?:s|season)\s*(?<s>\d{1,2}|x|ten)\b(?!\.\d)|\b(?:s|season)\s*(?<s>\d{1,2}|x|ten)\b(?!\.\d)(?:[\s,]*(?:of\s+|in\s+)?(?:c|ch|chap|chapter)\s*(?<c>\d)\b(?!\.\d))?")]
    private static partial Regex NamedSeason();

    [GeneratedRegex(@"^\W*(?:(?:and|what about|how about|does|is|will|can i play)\s+)?(\d{1,2})(?:\s+(?:work|works|supported|playable|ready|done))?\W*$")]
    private static partial Regex BareNumber();

    [GeneratedRegex(@"[a-z]+|\d+")]
    private static partial Regex Word();

    [GeneratedRegex(@"^\W*(?:what|whats|what's|what is|what was)\s+v?[\d.]+\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex WhatIs();

    [GeneratedRegex(@"\b(?:with|together|same|friend|friends|we|both|he|hes|she|shes|they|his|her|their)\b")]
    private static partial Regex Together();

    /// <summary>"4.05": up to Season 4 the second number had one digit.</summary>
    [GeneratedRegex(@"(?<![\d.])[2-4]\.0[1-9](?![\d.]*\d)")]
    private static partial Regex NoSuch();

    /// <summary>"4,5" and "4 5" with nothing else.</summary>
    [GeneratedRegex(@"^\s*v?(\d{1,2})[, ](\d{1,2})\s*\??\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Comma();
}
