using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher;

/// <summary>What the launcher says when a game or a server went down by itself: one line where the player looks, never a window.</summary>
public sealed partial class MainViewModel
{
    private readonly HashSet<GameCrash> _crashesSeen = [];
    private readonly Dictionary<int, DateTimeOffset> _crashesTold = [];
    private IReadOnlyList<string>? _failureLogs;

    /// <summary>What <see cref="Message"/> says was a crash: Home offers its logs.</summary>
    [ObservableProperty]
    public partial bool HasFailureLogs { get; set; }

    /// <summary>The game didn't start, closed at once or crashed.</summary>
    private void Fail(string problem, GameCrash? crash)
    {
        // Before the message, or he would offer help with that instead.
        var told = Parts?.Problems.See(GameProblem(crash)) == true;
        Fail(problem);
        if (told)
        {
            Parts!.Corey.Tell(CoreyNews.Problem);
        }

        (_failureLogs, HasFailureLogs) = (crash?.Logs, crash is not null);
        if (crash is not null && CurrentPage != LauncherPage.Home)
        {
            Toast("Fortnite crashed. Home says more.", "BadBrush");
        }
    }

    [RelayCommand]
    private Task SendFailureLogsAsync() => SendCrashLogsAsync(_failureLogs ?? []);

    /// <summary>One click: the crash's own logs and the usual ones, cleaned, as a zip in Downloads.</summary>
    private async Task SendCrashLogsAsync(IReadOnlyList<string> logs)
    {
        if (await PackLogsAsync(first: ReportAbout.Game, crash: logs) is { } bundle)
        {
            Toast($"{Path.GetFileName(bundle.Path)} is in your Downloads. Drag it into your report or message.", "GoodBrush");
            ShowInFolder(bundle.Path);
        }
    }

    /// <summary>Whether <paramref name="slot"/>'s server crashed since the last look. Says so once for a server that keeps crashing.</summary>
    private bool NoteCrash(ServerSlotView slot, string name)
    {
        // By the crash, not by the slot's count: a slot's number changes when one before it is removed.
        var crashed = slot.LastCrash is { } crash && _crashesSeen.Add(crash);
        var now = DateTimeOffset.Now;
        if (crashed && ServerTexts.TellsCrash(_crashesTold.TryGetValue(slot.Instance, out var told) ? told : null, now))
        {
            _crashesTold[slot.Instance] = now;
            Toast($"{name} crashed and is starting again", "BadBrush");
        }

        return crashed;
    }
}
