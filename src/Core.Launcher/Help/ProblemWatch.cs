using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>What the button under a problem does.</summary>
public enum ProblemStep
{
    /// <summary>Opens the filled-in form in the browser. Nothing is sent: the player presses Create there.</summary>
    Report,

    // Something the player can put right: then no report is offered.
    Servers,
    Builds,
    Dlls,
    Update,
}

/// <param name="Key">The same for the same problem, whichever server had it: it is told once a day.</param>
/// <param name="Say">What was seen and what to try first.</param>
/// <param name="Words">The same for the report, for whoever reads it there.</param>
/// <param name="Source">The server whose failed starts it is about: once that one is ready there is no problem any more.</param>
public sealed record SeenProblem(string Key, string Say, ProblemStep Step, string Words = "", ReportAbout About = ReportAbout.Game, IReadOnlyList<string>? Logs = null, int? Source = null)
{
    public string Button => Step switch
    {
        ProblemStep.Report => "Report it",
        ProblemStep.Update => "Update now",
        _ => "Show me",
    };
}

/// <summary>What the launcher knows around a problem.</summary>
/// <param name="Update">A newer launcher is out.</param>
/// <param name="OwnDlls">Core's DLLs come from a folder of the player's.</param>
public sealed record ProblemAround(string Build, BuildSupport Support, bool Update = false, bool OwnDlls = false);

/// <summary>Whether something that went wrong is a real problem, and whose: first what the player can put right, a report only after that.</summary>
public static class Problems
{
    /// <summary>One or two failed starts pass by themselves.</summary>
    public const int FailedStarts = 3;

    /// <summary>More doesn't fit into his bubble; the server's card has all of it.</summary>
    private const int LongestHint = 130;
    private const int LongestLine = 160;

    private const string Fatal = "[Fatal]";
    /// <summary>Core's words for an exe whose code it can't read at all: a packed or changed one.</summary>
    private const string Unreadable = "the exe's code isn't one Core can read";

    /// <summary>A server that doesn't get ready. Null until it has failed often enough.</summary>
    /// <param name="log">The newest lines of its log. "Finder: … not found" alone is in healthy ones too, so only what stopped it counts.</param>
    public static SeenProblem? Starts(ServerSlotView slot, string name, ProblemAround around, IReadOnlyList<string> log)
    {
        if (slot.FailedStarts < FailedStarts || slot.Held)
        {
            return null;
        }

        var seen = $"{name} didn't get ready {slot.FailedStarts} times in a row.";
        var fatal = log.LastOrDefault(line => line.Contains(Fatal, StringComparison.Ordinal));
        fatal = fatal?[(fatal.IndexOf(Fatal, StringComparison.Ordinal) + Fatal.Length)..].Trim();
        if (slot.Hint is { Length: > 0 } hint)
        {
            return new SeenProblem($"start.hint:{around.Build}", $"{seen} {(hint.Length <= LongestHint ? hint.TrimEnd('.') + "." : "Its card on Servers says what to do.")}", ProblemStep.Servers, Source: slot.Instance);
        }

        if (log.Any(line => line.Contains(Unreadable, StringComparison.Ordinal)))
        {
            return new SeenProblem($"start.copy:{around.Build}", $"{name} can't read this copy of the game. Unpack the build again into an empty folder, then it should start.", ProblemStep.Builds, Source: slot.Instance);
        }

        var code = !slot.TimedOut && slot.LastCrash is { } crash ? $" (0x{crash.Code:X8})" : "";
        return Fixable("start", seen, around, slot.Instance) ?? new SeenProblem(
            $"start:{around.Build}{code}",
            $"{seen} {(fatal is not null ? "Unpack the build again into an empty folder first, that's often it." : slot.TimedOut ? "Try just one server and restart the launcher first." : "Restart the launcher first, that gets the newest fixes.")}{Still(around)}",
            ProblemStep.Report,
            $"A server {(slot.TimedOut ? "wasn't ready in time" : "stopped before it was ready")}, {slot.FailedStarts} times in a row{code}.{(fatal is { Length: > 0 } ? $" Its log says: {(fatal.Length <= LongestLine ? fatal : fatal[..LongestLine] + "…")}" : "")}",
            Logs: slot.TimedOut ? null : slot.LastCrash?.Logs,
            Source: slot.Instance);
    }

    /// <summary>A server that went down in the middle of its work.</summary>
    public static SeenProblem Crash(string name, GameCrash crash, ProblemAround around) => Crashed("server", $"{name} crashed. It's starting again by itself.", "A server crashed", crash, around);

    public static SeenProblem Game(GameCrash crash, ProblemAround around) => Crashed("game", crash.Hang ? "Fortnite stopped answering and closed." : "Fortnite crashed.", crash.Hang ? "Fortnite stopped answering" : "Fortnite crashed", crash, around);

    private static SeenProblem Crashed(string kind, string seen, string words, GameCrash crash, ProblemAround around)
    {
        if (crash.Hint is { } hint)
        {
            return new SeenProblem($"{kind}.hint:{crash.Cause}", $"{seen} {hint}.", crash.Cause == CrashCause.Files ? ProblemStep.Builds : ProblemStep.Servers);
        }

        return Fixable(kind, seen, around, null) ?? new SeenProblem(
            $"{kind}:{around.Build}:{crash.Code:X8}",
            $"{seen} Restart the launcher first, that gets the newest fixes.{Still(around)}",
            ProblemStep.Report,
            $"{words} after {(crash.Ran.TotalMinutes < 1 ? $"{crash.Ran.TotalSeconds:0} seconds" : $"{crash.Ran.TotalMinutes:0} minutes")} (0x{crash.Code:X8}).",
            Logs: crash.Logs);
    }

    /// <summary>The own backend stopped by an error of its own (<see cref="Hosting.Backend.BackendHost.OwnFault"/>).</summary>
    public static SeenProblem Backend(string error, ProblemAround around) => Fixable("backend", "Core-Backend stopped.", around with { Support = BuildSupport.Full, OwnDlls = false }, null)
        ?? new SeenProblem("backend", "Core-Backend stopped with an error. Restart the launcher first. Still there? Report it, then we can fix it.", ProblemStep.Report, error.Split(" Logs → ")[0], ReportAbout.Backend);

    private static SeenProblem? Fixable(string kind, string seen, ProblemAround around, int? source) =>
        around.Support == BuildSupport.Unsupported ? new SeenProblem($"{kind}.build:{around.Build}", $"{seen} Core doesn't support {around.Build} yet, so pick a build it knows.", ProblemStep.Builds, Source: source)
        : around.OwnDlls ? new SeenProblem($"{kind}.dlls", $"{seen} You use Core DLLs of your own. Try Core's release first.", ProblemStep.Dlls, Source: source)
        : around.Update ? new SeenProblem($"{kind}.update", $"{seen} There's a newer launcher, and that may be all it needs.", ProblemStep.Update, Source: source)
        : null;

    private static string Still(ProblemAround around) => around.Support == BuildSupport.InProgress
        ? $" {around.Build} is still in development, so a report really helps!"
        : " Still there? Report it, then we can fix it.";
}

/// <summary>
/// The problem Corey has yet to tell. Each is told once a day, however often it happens and however the player answers, and only
/// while Corey is on: whoever switched him off wants to hear nothing. Used on the UI thread.
/// </summary>
public sealed class ProblemWatch(LookStore look, Func<DateOnly>? today = null)
{
    private readonly Func<DateOnly> _today = today ?? (() => DateOnly.FromDateTime(DateTime.Now));

    public SeenProblem? Pending { get; private set; }

    /// <summary>Whether Corey should tell it.</summary>
    public bool See(SeenProblem? problem)
    {
        if (problem is null || !look.Current.Corey || (look.Current.ProblemsTold.TryGetValue(problem.Key, out var told) && told == _today()))
        {
            return false;
        }

        Pending = problem;
        return true;
    }

    /// <summary>The server is ready after all.</summary>
    public void Over(int server) => Pending = Pending?.Source == server ? null : Pending;

    /// <summary>He tells it now.</summary>
    public SeenProblem? Take()
    {
        if (Pending is not { } problem)
        {
            return null;
        }

        Pending = null;
        var day = _today();
        look.Change(saved =>
        {
            foreach (var old in saved.ProblemsTold.Where(told => told.Value != day).Select(told => told.Key).ToList())
            {
                saved.ProblemsTold.Remove(old);
            }

            saved.ProblemsTold[problem.Key] = day;
        });
        return problem;
    }
}
