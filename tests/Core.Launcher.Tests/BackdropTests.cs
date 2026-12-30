using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Which picture is behind the pages, and when it changes.</summary>
public sealed class BackdropTests
{
    private static readonly string[] Names = ["a", "b", "c"];

    [Fact]
    public void ItOpensWithAnotherPictureThanLastTime()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("look.json");
        var last = "";
        for (var start = 0; start < 20; ++start)
        {
            OnUi(() =>
            {
                var look = new LookStore(path);
                look.Change(settings => settings.Animations = false);
                var backdrop = Make(look, new AppActivity(look), new FakeClock(), start);
                Assert.NotEqual(last, backdrop.Shown);
                last = backdrop.Shown!;
                Assert.Equal(last, new LookStore(path).Current.LastPicture);
            });
        }
    }

    [Fact]
    public void WithNothingMovingOnlyAskingChangesIt() => OnUi(() =>
    {
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        look.Change(settings => settings.Animations = false);
        var clock = new FakeClock();
        var backdrop = Make(look, new AppActivity(look), clock, 1);
        Assert.Equal((0, 0d), (clock.Waiting, backdrop.Cover));

        for (var turn = 0; turn < 50; ++turn)
        {
            var before = backdrop.Shown;
            backdrop.Next();
            Assert.NotEqual(before, backdrop.Shown);
            Assert.Equal(0, backdrop.Cover);
        }
    });

    [Fact]
    public void PicturesOffShowsTheGradientAndOnBringsOneBack() => OnUi(() =>
    {
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        look.Change(settings => settings.Animations = false);
        var backdrop = Make(look, new AppActivity(look), new FakeClock(), 1);

        look.Change(settings => settings.Pictures = false);
        Assert.Null(backdrop.Shown);
        backdrop.Next();
        Assert.Null(backdrop.Shown);
        look.Change(settings => settings.Pictures = true);
        Assert.NotNull(backdrop.Shown);
    });

    [Fact]
    public void ItDarkensChangesAndComesBackAndRestsWhenNobodyLooks() => OnUi(() =>
    {
        Assert.SkipUnless(SystemParameters.ClientAreaAnimation, "Windows' animations are off here");
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        var activity = new AppActivity(look);
        var clock = new FakeClock();
        var backdrop = Make(look, activity, clock, 1);
        Until(() => backdrop.Shown is not null);
        var first = backdrop.Shown;

        clock.Turn(Backdrop.PictureStays.TotalSeconds + 0.1);
        Until(() => backdrop.Cover > 0);
        Assert.Equal((first, Backdrop.Darkest), (backdrop.Shown, backdrop.Cover));
        clock.Turn(Backdrop.FadeOut.TotalSeconds + 0.1);
        var second = backdrop.Shown;
        Assert.NotEqual(first, second);
        Assert.Equal(0, backdrop.Cover);

        activity.SetMinimized(true);
        Assert.Equal(0, clock.Waiting);
        clock.Turn(1000);
        Assert.Equal(second, backdrop.Shown);
        activity.SetMinimized(false);
        Assert.Equal(1, clock.Waiting);

        // Minimized in the middle of a fade: the change is finished, not left dark.
        backdrop.Next();
        Until(() => backdrop.Cover > 0);
        activity.SetMinimized(true);
        Assert.NotEqual(second, backdrop.Shown);
        Assert.Equal((0, 0d), (clock.Waiting, backdrop.Cover));
    });

    [Fact]
    public void ClickingInAndOutOfTheLauncherDoesNotHoldAPictureBack() => OnUi(() =>
    {
        Assert.SkipUnless(SystemParameters.ClientAreaAnimation, "Windows' animations are off here");
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        var activity = new AppActivity(look);
        var clock = new FakeClock();
        var backdrop = Make(look, activity, clock, 1);
        Until(() => backdrop.Shown is not null);
        for (var click = 0; click < 10; ++click)
        {
            clock.Turn(2.9);
            activity.SetFocused(click % 2 == 0);
            Assert.Equal(1, clock.Waiting);
        }

        Assert.Equal(0, backdrop.Cover);
        clock.Turn(1.1);
        Until(() => backdrop.Cover > 0);
    });

    [Fact]
    public void APauseKeepsTheTimeAlreadyWaited() => OnUi(() =>
    {
        Assert.SkipUnless(SystemParameters.ClientAreaAnimation, "Windows' animations are off here");
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        var activity = new AppActivity(look);
        var clock = new FakeClock();
        var backdrop = Make(look, activity, clock, 1);
        Until(() => backdrop.Shown is not null);

        void Pause()
        {
            activity.SetMinimized(true);
            Assert.Equal(0, clock.Waiting);
            clock.Turn(500);
            activity.SetMinimized(false);
        }

        clock.Turn(20);
        Pause();
        clock.Turn(9);
        Assert.Equal((0, 1), (backdrop.Cover, clock.Waiting));

        // One second left: it stays a little longer, so the change isn't the first thing seen.
        Pause();
        clock.Turn(Backdrop.AtLeast.TotalSeconds - 0.5);
        Assert.Equal((0, 1), (backdrop.Cover, clock.Waiting));
        clock.Turn(0.6);
        Until(() => backdrop.Cover > 0);
    });

    [Fact]
    public void ThePicturesInsideTheExeAllOpen()
    {
        Assert.True(Pictures.Names.Count >= 5);
        Assert.All(Pictures.Names, name => Assert.Matches(@"^background.*\.(jpg|png)$", name));
    }

    private static Backdrop Make(LookStore look, AppActivity activity, FakeClock clock, int seed) => new(look, activity, clock, Names,
        (_, _) =>
        {
            var picture = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32, null, new byte[4], 4);
            picture.Freeze();
            return picture;
        }, new Random(seed));

    private static void Until(Func<bool> done)
    {
        for (var turn = 0; turn < 500 && !done(); ++turn)
        {
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Thread.Sleep(5);
        }

        Assert.True(done());
    }

    private static void OnUi(Action test)
    {
        Exception? failure = null;
        var ui = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            // Not Record.Exception: it lets a skip through, which ends the whole run on a thread of our own.
            try
            {
                test();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        }
    }
}
