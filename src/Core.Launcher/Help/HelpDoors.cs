namespace Core.Launcher;

/// <summary>The doors of the real launcher.</summary>
public sealed class HelpDoors(MainViewModel model, LauncherParts parts) : IHelpDoors
{
    private const string ReleasesUrl = MainViewModel.GitHubUrl + "/releases/latest";

    public void Open(LauncherPage page) => model.CurrentPage = page;

    public void OpenSettings(int tab) => model.OpenSettingsTabCommand.Execute(tab.ToString());

    public void OpenPanel(string page)
    {
        if (model.Host.Backend.AdminPanelUrl is { } url)
        {
            model.OpenLinkCommand.Execute(url + page);
        }
    }

    public bool Can(string what) => what switch
    {
        "discord" or "tour" or "news" => true,
        "account" => model.ShowAccount is not null,
        "update" => model.HasUpdate,
        "checkupdates" => model.CanCheckForUpdates,
        _ => false,
    };

    public Task DoAsync(string what)
    {
        switch (what)
        {
            case "discord":
                model.OpenLinkCommand.Execute(MainViewModel.DiscordUrl);
                break;
            case "tour":
                parts.Corey.StartTour();
                break;
            case "news":
                model.OpenLinkCommand.Execute(ReleasesUrl);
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
