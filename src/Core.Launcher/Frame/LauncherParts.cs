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
        MusicFolder = model.Host.Paths.OwnMusic;
        Look = new LookStore(model.Host.Paths.Look, model.Host.Log.Write);
        Activity = new AppActivity(Look);
        Backdrop = new Backdrop(Look, Activity);
        // Only the app itself makes a sound: tests and pictures make the window too.
        Music = System.Windows.Application.Current is App ? Jukebox.Create(Look, Activity, model.Host) : new SilentMusic(Look);
        Streak = new Streak(Look);
        Corey = new LiveCorey();
        Problems = new ProblemWatch(Look);
        Admin = new BackendAdminActions(BackendAdminActions.CreateHttpClient(), () => model.Host.Backend.LocalEndpoint, () => State!.BuildVersion, () => State!.PlayerName);
        State = new LauncherState(model, this);
        Help = new CoreyHelp(State, Admin, new HelpDoors(model, this));
        // Discord may have been started or restarted while the launcher was in the background.
        Activity.Changed += () =>
        {
            if (Activity.Focused)
            {
                model.Host.RichPresence.Reconnect();
            }
        };
        Wardrobe = new Wardrobe(Look, () => State.BuildVersion);
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.SelectedBuild))
            {
                Wardrobe.Refresh();
            }
        };
        Welcome = new Welcome(this, model);
        Hello = new HomeHello(this, model);
    }

    public LookStore Look { get; }

    public AppActivity Activity { get; }

    public IBackdrop Backdrop { get; }

    public IMusic Music { get; }

    /// <summary>Where the player puts mp3 files of their own.</summary>
    public string MusicFolder { get; }

    public ICorey Corey { get; }

    /// <summary>What went wrong and wasn't told yet.</summary>
    public ProblemWatch Problems { get; }

    public IStreak Streak { get; }

    public IHelp Help { get; }

    public IAdminActions Admin { get; }

    /// <summary>What the launcher really knows right now, for the help's answers, Discord and Corey.</summary>
    public ILauncherState State { get; }

    /// <summary>What Corey wears, and what is his to wear.</summary>
    public Wardrobe Wardrobe { get; }

    /// <summary>The first start's intro, Corey's question and the tour.</summary>
    public Welcome Welcome { get; }

    /// <summary>Home's greeting, and the builds played last.</summary>
    public HomeHello Hello { get; }
}
