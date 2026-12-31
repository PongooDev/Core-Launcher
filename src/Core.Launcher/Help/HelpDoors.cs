using Core.Launcher.Hosting;

namespace Core.Launcher;

/// <summary>The doors of the real launcher.</summary>
public sealed class HelpDoors(MainViewModel model, LauncherParts parts) : IHelpDoors
{
    public void Open(LauncherPage page) => model.CurrentPage = page;

    public void OpenSettings(int tab) => model.OpenSettingsTabCommand.Execute(tab.ToString());

    public void OpenPanel(string page) => model.OpenAdminPage(page);

    public async Task<string> StatsAsync()
    {
        await model.Stats.RefreshAsync();
        return model.Stats is { HasStats: true } stats ? $"{stats.Wins} wins, {stats.Eliminations} eliminations, {stats.Matches} matches."
            : model.Host.Clients.Count > 0 ? "I count after the match. Close the game and ask again." : model.Stats.Note;
    }

    public bool Can(string what) => what switch
    {
        "discord" or "tour" or "news" or "logs" or "report" or "invite" => true,
        "account" => model.ShowAccount is not null,
        "update" => model.HasUpdate,
        "checkupdates" => model.CanCheckForUpdates,
        _ => false,
    };

    public void Report(string words, ReportAbout about) => model.Report(words, about);

    public Task DoAsync(string what)
    {
        switch (what)
        {
            case "discord":
                model.OpenLinkCommand.Execute(MainViewModel.DiscordUrl);
                break;
            case "logs":
                return model.SendLogsAsync();
            case "report":
                model.Report();
                break;
            case "invite":
                return model.InviteFriendAsync();
            case "tour":
                parts.Corey.StartTour();
                break;
            case "news":
                model.OpenLinkCommand.Execute(CoreLinks.Releases);
                break;
            case "account":
                model.ShowAccount?.Invoke();
                break;
            case "update":
                return model.UpdateLauncherCommand.ExecuteAsync(null);
            case "checkupdates":
                model.CheckForUpdatesCommand.Execute(null);
                break;
        }

        return Task.CompletedTask;
    }
}
