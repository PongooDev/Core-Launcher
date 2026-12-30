using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// What the window is made of besides the pages: background, music, Corey, the streak and the help. Each is an interface
/// with one class behind it, made here and nowhere else.
/// </summary>
public sealed class LauncherParts
{
    public LauncherParts(MainViewModel model)
    {
        Look = new LookStore(model.Host.Paths.Look, model.Host.Log.Write);
        Activity = new AppActivity(Look);
        Backdrop = new Backdrop(Look, Activity);
        Music = new SilentMusic(Look);
        Streak = new StillStreak(Look);
        Corey = new StillCorey();
        Admin = new BackendAdminActions(BackendAdminActions.CreateHttpClient(), () => model.Host.Backend.LocalEndpoint, () => State!.BuildVersion);
        State = new LauncherState(model, this);
        Help = new CoreyHelp(State, Admin, new HelpDoors(model, this));
    }

    public LookStore Look { get; }

    public AppActivity Activity { get; }

    public IBackdrop Backdrop { get; }

    public IMusic Music { get; }

    public ICorey Corey { get; }

    public IStreak Streak { get; }

    public IHelp Help { get; }

    public IAdminActions Admin { get; }

    /// <summary>What the launcher really knows right now, for the help's answers, Discord and Corey.</summary>
    public ILauncherState State { get; }
}
