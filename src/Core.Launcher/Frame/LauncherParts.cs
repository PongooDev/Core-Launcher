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
        Admin = new NoAdminActions();
        Help = new NoHelp();
        State = new LauncherState(model, this);
        Welcome = new Welcome(this, model);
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

    /// <summary>The first start's intro, Corey's question and the tour.</summary>
    public Welcome Welcome { get; }
}
