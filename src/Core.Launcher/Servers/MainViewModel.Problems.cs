using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>What went wrong, handed to Corey (<see cref="ProblemWatch"/>), and what his button does.</summary>
public sealed partial class MainViewModel
{
    private const int LogTail = 300;

    private readonly Dictionary<int, int> _failedStarts = [];

    /// <summary>Whether <paramref name="problem"/> is his to tell; he does it once he is seen and no game is in front.</summary>
    private bool TellProblem(SeenProblem? problem)
    {
        if (Parts?.Problems.See(problem) != true)
        {
            return false;
        }

        Parts.Corey.Tell(CoreyNews.Problem);
        return true;
    }

    private void WatchServer(ServerSlotView slot, string name, bool crashed)
    {
        if (slot.State == ServerState.Ready)
        {
            Parts?.Problems.Over(slot.Instance);
        }

        // Its log is only read when one more start has failed.
        var before = _failedStarts.GetValueOrDefault(slot.Instance);
        _failedStarts[slot.Instance] = slot.FailedStarts;
        if (slot.FailedStarts >= Problems.FailedStarts && slot.FailedStarts != before)
        {
            TellProblem(Problems.Starts(slot, name, Around(_host.ServerBuild(slot.Instance)), [.. _host.ServerLog(slot.Instance).Snapshot().TakeLast(LogTail)]));
        }
        else if (crashed && slot.FailedStarts == 0 && slot.LastCrash is { } crash)
        {
            TellProblem(Problems.Crash(name, crash, Around(_host.ServerBuild(slot.Instance))));
        }
    }

    private ProblemAround Around(BuildSettings? build) => new(
        build is null ? "this build" : KnownBuilds.VersionOf(build.Changelist) ?? build.Name,
        build is null ? BuildSupport.Full : KnownBuilds.SupportOf(build.Changelist),
        HasUpdate,
        _host.Settings.Dlls.Source == DllSource.Local);

    private SeenProblem? GameProblem(GameCrash? crash) => crash is null ? null : Problems.Game(crash, Around(_host.Settings.FindSelectedBuild()));

    /// <summary>The player pressed the button under it.</summary>
    public void Answer(SeenProblem problem)
    {
        switch (problem.Step)
        {
            case ProblemStep.Report:
                Report(problem.Words, problem.About, crash: problem.Logs, send: true);
                break;
            case ProblemStep.Servers:
                CurrentPage = LauncherPage.Servers;
                break;
            case ProblemStep.Builds:
                OpenSettingsTabCommand.Execute("0");
                break;
            case ProblemStep.Dlls:
                OpenSettingsTabCommand.Execute("1");
                break;
            case ProblemStep.Update:
                UpdateLauncherCommand.Execute(null);
                break;
        }
    }
}
