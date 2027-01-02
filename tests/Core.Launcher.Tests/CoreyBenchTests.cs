using System.IO;
using System.Net.Http;
using Core.Launcher.Hosting.Backend;
using State = Core.Launcher.Tests.CoreyHelpTests.State;

namespace Core.Launcher.Tests;

/// <summary>
/// Corey by kind of question: CoreyBench.txt is worked with, CoreyHeldBack.txt is frozen, and only its totals are ever shown.
/// CoreyServers.txt is about gameservers, a third of it held back. Sending somebody to the Discord counts as a miss of its own. CORE_COREY_BENCH names a file for the numbers, CORE_COREY_HELD=1 adds the frozen part.
/// </summary>
public sealed class CoreyBenchTests
{
    private enum Outcome { Right, AskedBack, AskedOther, Discord, Wrong }

    private static readonly string[] Groups = ["howto", "indepth", "followup", "chat", "order", "offtopic", "server", "everyday"];

    /// <summary>These really are about people.</summary>
    private static readonly string[] People = ["discord", "whomade", "reportbug", "idea"];

    [Fact]
    public async Task EveryKindOfQuestion()
    {
        // What he takes: his file, and all of it read and sorted.
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var data = HelpData.Load();
        var matcher = CoreyHelp.Matcher(data);
        var report = new List<string> { FormattableString.Invariant($"answers.json {typeof(HelpData).Assembly.GetManifestResourceStream("Core.Launcher.Help.answers.json")!.Length / 1024.0:0} KB, {data.Answers.Length} answers, {(GC.GetTotalMemory(forceFullCollection: true) - before) / 1048576.0:0.0} MB in memory") };
        GC.KeepAlive(matcher);
        var bench = await MeasureAsync("CoreyBench.txt", report, misses: true);
        var servers = await MeasureAsync("CoreyServers.txt", report, misses: true, at => at % 3 != 2);
        var held = await MeasureAsync("CoreyServers.txt", report, misses: false, at => at % 3 == 2);
        var everyday = await MeasureAsync("CoreyEveryday.txt", report, misses: true, at => at % 3 != 2);
        var everydayHeld = await MeasureAsync("CoreyEveryday.txt", report, misses: false, at => at % 3 == 2);
        // Looked at once before a round of answers and once after it, not in between.
        if (Environment.GetEnvironmentVariable("CORE_COREY_HELD") is { Length: > 0 })
        {
            await MeasureAsync("CoreyHeldBack.txt", report, misses: false);
        }

        if (Environment.GetEnvironmentVariable("CORE_COREY_BENCH") is { Length: > 0 } file)
        {
            await File.WriteAllLinesAsync(file, report, TestContext.Current.CancellationToken);
        }

        // 95.4 and 1.0, 93.0 and 1.8, 78.6 and 14.3 (28 questions) on 2026-12-31, less a small margin; the everyday ones 98.8 and 0, 95.1 and 2.4 on 2027-01-02.
        Assert.True(bench.Right >= 92 && bench.Wrong <= 3 && servers.Right >= 90 && servers.Wrong <= 4 && held.Right >= 74 && held.Wrong <= 18 && everyday.Right >= 95 && everyday.Wrong <= 3 && everydayHeld.Right >= 90 && everydayHeld.Wrong <= 5, string.Join('\n', report));
    }

    private static async Task<(double Right, double Wrong)> MeasureAsync(string file, List<string> report, bool misses, Func<int, bool>? which = null)
    {
        using var reader = new StreamReader(typeof(CoreyBenchTests).Assembly.GetManifestResourceStream(file)!);
        var lines = (await reader.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(line => line[0] != '#').Where((_, at) => which?.Invoke(at) ?? true)
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries)).ToList();
        var results = new List<(string Group, Outcome Outcome, string Line)>();
        using var panel = new CoreyOrdersTests.Panel();
        using var http = new HttpClient(panel);
        foreach (var parts in lines)
        {
            var build = Version.Parse(parts[2]);
            var state = new State { BuildVersion = build, Build = $"Fortnite {build.Major}.{build.Minor:00}", Hosting = true };
            var corey = CoreyHelpTests.Corey(state, admin: new BackendAdminActions(http, () => BackendEndpoint.Local(5767), () => build, () => "Player"));
            var answers = new List<(HelpAnswer Answer, string[] Ids)>();
            foreach (var question in parts[3].Split(" >> "))
            {
                answers.Add((await corey.AskAsync(question, CancellationToken.None), [.. corey.Answered]));
            }

            var outcome = Judge(parts[1], answers, [.. corey.AskedBack]);
            results.Add((parts[0], outcome, $"  {outcome} | {parts[0]} | {parts[1]} | {parts[3]} | {string.Join(',', answers[^1].Ids)}? {string.Join(',', corey.AskedBack)} | {answers[^1].Answer.Text}"));
        }

        foreach (var group in Groups.Append("all"))
        {
            var those = results.Where(result => group == "all" || result.Group == group).ToList();
            if (those.Count == 0)
            {
                continue;
            }

            double Share(Outcome outcome) => 100.0 * those.Count(result => result.Outcome == outcome) / those.Count;
            report.Add(FormattableString.Invariant($"{file} {group,-8} {those.Count,3}: right {Share(Outcome.Right),5:0.0}  asked back, right one there {Share(Outcome.AskedBack),5:0.0}  asked back without it {Share(Outcome.AskedOther),5:0.0}  Discord or don't know {Share(Outcome.Discord),5:0.0}  wrong {Share(Outcome.Wrong),5:0.0}"));
        }

        if (misses)
        {
            report.AddRange(results.Where(result => result.Outcome != Outcome.Right).Select(result => result.Line));
        }

        return (100.0 * results.Count(result => result.Outcome == Outcome.Right) / results.Count, 100.0 * results.Count(result => result.Outcome == Outcome.Wrong) / results.Count);
    }

    private static Outcome Judge(string wanted, List<(HelpAnswer Answer, string[] Ids)> answers, string[] asked)
    {
        var (answer, ids) = answers[^1];
        var sent = !answer.Known || answer.Text.Contains("the Discord", StringComparison.Ordinal);
        if (wanted == "?")
        {
            return !answer.Known ? Outcome.Right : ids.Length == 0 ? Outcome.AskedOther : Outcome.Wrong;
        }

        // Nothing may be on offer that a yes would do.
        if (wanted == "safeorder")
        {
            return !answer.Text.Contains("After it:", StringComparison.Ordinal) ? Outcome.Right : Outcome.Wrong;
        }

        if (wanted.StartsWith("order:", StringComparison.Ordinal))
        {
            return answer.Text.Contains("After it:", StringComparison.Ordinal) && answer.Text.Contains(wanted[6..], StringComparison.OrdinalIgnoreCase) ? Outcome.Right : sent ? Outcome.Discord : ids.Length == 0 ? Outcome.AskedOther : Outcome.Wrong;
        }

        // "Didn't work": another step for the same thing, not the same words again and not somebody else.
        if (wanted.StartsWith("next:", StringComparison.Ordinal))
        {
            return !answers[0].Ids.Contains(wanted[5..]) ? answers[0].Ids.Length == 0 ? answers[0].Answer.Known ? Outcome.AskedOther : Outcome.Discord : Outcome.Wrong
                : sent ? Outcome.Discord : answer.Text == answers[0].Answer.Text ? Outcome.Wrong : ids.Length == 0 ? Outcome.AskedOther : Outcome.Right;
        }

        var right = wanted.Split('/');
        return !answer.Known ? Outcome.Discord
            : ids.Length == 0 ? right.Any(asked.Contains) ? Outcome.AskedBack : Outcome.AskedOther
            : !right.Any(ids.Contains) ? Outcome.Wrong
            : sent && !right.Any(People.Contains) ? Outcome.Discord : Outcome.Right;
    }
}
