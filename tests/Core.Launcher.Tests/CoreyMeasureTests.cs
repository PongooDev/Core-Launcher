using System.Diagnostics;
using System.IO;
using State = Core.Launcher.Tests.CoreyHelpTests.State;

namespace Core.Launcher.Tests;

/// <summary>
/// How often Corey is right, and how often he is confidently wrong, on questions that aren't in his file
/// (CoreyQuestions.txt). Every third one is held back: only its numbers are shown, never which ones he missed. The ones in
/// CoreyPractice.txt he was tuned on.
/// CORE_COREY_MEASURE names a file for the numbers.
/// </summary>
public sealed class CoreyMeasureTests
{
    private enum Outcome { Right, AskedBack, AskedOther, Unknown, Wrong }

    private sealed record Asked(string Wanted, Version Build, string[] Questions);

    [Fact]
    public async Task NewQuestions()
    {
        var all = Read("CoreyQuestions.txt");
        Assert.True(all.Count >= 150);
        var report = new List<string>();
        var (right, wrong) = await MeasureAsync("tuning", all.Where((_, at) => at % 3 != 2), report, misses: true);
        var (heldRight, heldWrong) = await MeasureAsync("held back", all.Where((_, at) => at % 3 == 2), report, misses: false);
        var (practised, practisedWrong) = await MeasureAsync("practice", Read("CoreyPractice.txt"), report, misses: true);
        report.Add(await SpeedAsync(all));
        if (Environment.GetEnvironmentVariable("CORE_COREY_MEASURE") is { Length: > 0 } file)
        {
            await File.WriteAllLinesAsync(file, report, TestContext.Current.CancellationToken);
        }

        // What he reached on 2026-12-30, less a small margin (82/0.6, 58/11.7 and 81/2.0).
        Assert.True(right >= 79 && wrong <= 2 && heldRight >= 55 && heldWrong <= 13 && practised >= 78 && practisedWrong <= 4, string.Join('\n', report));
    }

    private static List<Asked> Read(string file)
    {
        using var reader = new StreamReader(typeof(CoreyMeasureTests).Assembly.GetManifestResourceStream(file)!);
        return [.. reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(line => line[0] != '#')
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries)).Select(parts => new Asked(parts[0], Version.Parse(parts[1]), parts[2].Split(" >> ")))];
    }

    private static async Task<(double Right, double Wrong)> MeasureAsync(string name, IEnumerable<Asked> questions, List<string> report, bool misses)
    {
        var results = new List<(Asked Asked, Outcome Outcome, string Got)>();
        var matcher = CoreyHelp.Matcher(HelpData.Load());
        foreach (var asked in questions)
        {
            var corey = CoreyHelpTests.Corey(new State { BuildVersion = asked.Build, Build = $"Fortnite {asked.Build.Major}.{asked.Build.Minor:00}" });
            HelpAnswer? answer = null;
            foreach (var question in asked.Questions)
            {
                answer = await corey.AskAsync(question, CancellationToken.None);
            }

            results.Add((asked, Judge(asked.Wanted, answer!, corey), string.Join(',', corey.Answered) + (corey.AskedBack.Count > 0 ? "? " + string.Join(',', corey.AskedBack) : "") + " " + string.Join(' ', matcher.Find(asked.Questions[^1]).Take(3).Select(hit => FormattableString.Invariant($"{hit.Id}={hit.Score:0.00}")))));
        }

        double Share(params Outcome[] outcomes) => 100.0 * results.Count(result => outcomes.Contains(result.Outcome)) / results.Count;
        report.Add(FormattableString.Invariant($"{name}: {results.Count} questions, right {Share(Outcome.Right):0.0} %, asked back with the right one {Share(Outcome.AskedBack):0.0} %, asked back without it {Share(Outcome.AskedOther):0.0} %, didn't know {Share(Outcome.Unknown):0.0} %, wrong {Share(Outcome.Wrong):0.0} %"));
        if (misses)
        {
            report.AddRange(results.Where(result => result.Outcome != Outcome.Right).Select(result => $"  {result.Outcome} | {result.Asked.Wanted} | {string.Join(" >> ", result.Asked.Questions)} | {result.Got}"));
        }

        return (Share(Outcome.Right), Share(Outcome.Wrong));
    }

    private static Outcome Judge(string wanted, HelpAnswer answer, CoreyHelp corey)
    {
        var parts = wanted.Split('+').Select(part => part.Split('/')).ToList();
        if (!answer.Known)
        {
            return parts[0].Contains("?") ? Outcome.Right : Outcome.Unknown;
        }

        if (corey.Answered.Count == 0)
        {
            return parts.Any(part => part.Any(corey.AskedBack.Contains)) ? Outcome.AskedBack : Outcome.AskedOther;
        }

        return parts.All(part => part.Any(corey.Answered.Contains)) ? Outcome.Right : Outcome.Wrong;
    }

    private static async Task<string> SpeedAsync(List<Asked> all)
    {
        var corey = CoreyHelpTests.Corey(new State());
        await corey.AskAsync("hi", CancellationToken.None);
        var times = new List<double>();
        foreach (var asked in all)
        {
            var clock = Stopwatch.StartNew();
            await corey.AskAsync(asked.Questions[0], CancellationToken.None);
            times.Add(clock.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        return FormattableString.Invariant($"a lookup: {times[times.Count / 2]:0.0} ms in the middle, {times[^1]:0.0} ms at most");
    }
}
