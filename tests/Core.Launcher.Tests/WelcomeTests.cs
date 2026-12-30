using System.Windows;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>The first start: intro, then the question, then the tour; each once, and always possible to leave.</summary>
public sealed class WelcomeTests
{
    private static readonly int Stops = TourPlan.Stops.Count;

    [Fact]
    public void TheIntroComesFirstThenTheQuestionThenTheTour()
    {
        using var folder = new TempFolder();
        var flow = new WelcomeFlow(new LookStore(folder.Combine("look.json")), Stops);

        flow.Open();
        Assert.Equal(WelcomeStep.Intro, flow.Step);
        flow.Quiet();
        Assert.Equal(WelcomeStep.Intro, flow.Step);
        flow.IntroOver();
        Assert.Equal(WelcomeStep.Nothing, flow.Step);
        flow.Quiet();
        Assert.Equal(WelcomeStep.Question, flow.Step);
        flow.Answer(true);
        for (var stop = 0; stop < Stops; ++stop)
        {
            Assert.Equal((WelcomeStep.Tour, stop, stop == Stops - 1), (flow.Step, flow.Index, flow.Last));
            flow.Next();
        }

        Assert.Equal(WelcomeStep.Nothing, flow.Step);
    }

    [Fact]
    public void BothComeOnlyOnceInTheLaunchersLife()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("look.json");
        var first = new WelcomeFlow(new LookStore(path), Stops);
        first.Open();
        // Closed in the middle of the intro: it isn't shown again, but he still asks.
        var second = new WelcomeFlow(new LookStore(path), Stops);
        second.Open();
        Assert.Equal(WelcomeStep.Nothing, second.Step);
        second.Quiet();
        Assert.Equal(WelcomeStep.Question, second.Step);
        second.Answer(false);
        Assert.Equal(WelcomeStep.Nothing, second.Step);

        var third = new WelcomeFlow(new LookStore(path), Stops);
        third.Open();
        third.Quiet();
        Assert.Equal((WelcomeStep.Nothing, false), (third.Step, third.Asks));
    }

    [Fact]
    public void SkipLeavesFromEverywhere()
    {
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        var flow = new WelcomeFlow(look, Stops);
        flow.Open();
        flow.Skip();
        Assert.Equal(WelcomeStep.Nothing, flow.Step);
        flow.Quiet();
        flow.Skip();
        Assert.Equal((WelcomeStep.Nothing, true), (flow.Step, look.Current.TourSeen));
        flow.StartTour();
        flow.Next();
        flow.Next();
        flow.Back();
        Assert.Equal(1, flow.Index);
        flow.Skip();
        Assert.Equal(WelcomeStep.Nothing, flow.Step);
        flow.StartTour();
        Assert.Equal((WelcomeStep.Tour, 0), (flow.Step, flow.Index));
    }

    [Fact]
    public void AQuestionThatWasDisturbedComesBack()
    {
        using var folder = new TempFolder();
        var flow = new WelcomeFlow(new LookStore(folder.Combine("look.json")), Stops);
        flow.Quiet();
        Assert.Equal(WelcomeStep.Nothing, flow.Step);
        flow.Open();
        flow.IntroOver();
        flow.Quiet();
        flow.Disturbed();
        Assert.Equal((WelcomeStep.Nothing, true), (flow.Step, flow.Asks));
        flow.Quiet();
        Assert.Equal(WelcomeStep.Question, flow.Step);
        flow.Answer(true);
        flow.Disturbed();
        Assert.Equal(WelcomeStep.Tour, flow.Step);
    }

    [Fact]
    public void HeOnlyAsksInAQuietMoment()
    {
        Assert.True(Welcome.IsQuiet(LauncherPage.Home, busy: false, installing: false, backendRunning: true, failed: false, gameRunning: false));
        Assert.False(Welcome.IsQuiet(LauncherPage.Settings, false, false, true, false, false));
        Assert.False(Welcome.IsQuiet(LauncherPage.Home, true, false, true, false, false));
        Assert.False(Welcome.IsQuiet(LauncherPage.Home, false, true, true, false, false));
        Assert.False(Welcome.IsQuiet(LauncherPage.Home, false, false, false, false, false));
        Assert.False(Welcome.IsQuiet(LauncherPage.Home, false, false, true, true, false));
        Assert.False(Welcome.IsQuiet(LauncherPage.Home, false, false, true, false, true));
    }

    [Theory]
    [InlineData(IntroPlan.StrikeFirst)]
    [InlineData(IntroPlan.Strike)]
    [InlineData(IntroPlan.StrikeLast)]
    public void TheIntroIsShortAndFlashesOnce(double strike)
    {
        Assert.InRange(IntroPlan.Length(false, strike), 8000, 10000);
        var peaks = 0;
        var before = 0d;
        var rising = false;
        for (var ms = 0d; ms <= IntroPlan.Length(false, strike); ms += 10)
        {
            var flash = IntroPlan.At(ms, false, strike).Flash;
            Assert.InRange(flash, 0, 0.35);
            if (flash > before && !rising)
            {
                ++peaks;
            }

            (rising, before) = (flash > before, flash);
        }

        Assert.Equal(1, peaks);
        Assert.Equal((1d, 1d, "land"), (IntroPlan.At(strike + IntroPlan.Landed, false, strike) is var last ? last.Leave : 0, last.Open, last.Anim));
    }

    [Fact]
    public void HeIsNeverThrownFromOnePlaceToAnother()
    {
        var before = IntroPlan.At(IntroPlan.Strike + IntroPlan.Jump, false);
        for (var ms = IntroPlan.Strike + IntroPlan.Jump; ms <= IntroPlan.Length(false); ms += 10)
        {
            var now = IntroPlan.At(ms, false);
            Assert.InRange(Math.Abs(now.X - before.X) + Math.Abs(now.Y - before.Y), 0, 2);
            before = now;
        }

        Assert.Equal((0d, 0d), (IntroPlan.At(IntroPlan.Strike, false).X, IntroPlan.At(IntroPlan.Strike, false).Y));
    }

    [Fact]
    public void TheStrikeWaitsForTheMusicWhenThatFits()
    {
        Assert.Equal(4700, IntroPlan.StrikeFor(900, 3800));
        Assert.Equal(IntroPlan.Strike, IntroPlan.StrikeFor(900, null));
        // The track has been playing for a while, or the bus is already on its way.
        Assert.Equal(IntroPlan.Strike, IntroPlan.StrikeFor(900, -2000));
        Assert.Equal(IntroPlan.Strike, IntroPlan.StrikeFor(1200, 3500));
    }

    [Fact]
    public void WithoutAnimationsTheIntroIsTwoStillPictures()
    {
        for (var ms = 0; ms < IntroPlan.Length(still: true); ms += 50)
        {
            var now = IntroPlan.At(ms, true);
            Assert.Equal((1d, 0d, 0d, 0d, 0d), (now.Sky, now.Slide, now.Flash, now.Bolt, now.Leave));
            Assert.Equal(ms < 1200 ? "intro_logo" : "idle", now.Anim);
        }
    }

    [Theory]
    [InlineData(1060, 595)]
    [InlineData(1180, 740)]
    [InlineData(2560, 1400)]
    public void TheCardStaysInTheWindowAndOffWhatItShows(double width, double height)
    {
        var window = new Size(width, height);
        var card = new Size(318, 130);
        Rect[] targets =
        [
            new(10, 100, 164, 38), new(10, 320, 164, 38), new(10, height - 180, 164, 38),
            new(216, height - 90, 240, 60), new(width - 234, height - 94, 206, 72),
        ];
        foreach (var target in targets)
        {
            var place = TourPlan.Place(target, card, window);
            var box = new Rect(place.Card, card);
            Assert.True(new Rect(window).Contains(box), $"{target}: {box}");
            Assert.False(box.IntersectsWith(target), $"{target}: {box}");
            Assert.InRange(place.Feet.Y, 100, height);
            Assert.InRange(place.Feet.X, 40, width - 40);
        }
    }

    [Fact]
    public void TheTourIsShort() => Assert.True(Stops == 5 && TourPlan.Stops.All(stop => stop.Text.Length <= 140), "five stops with a sentence or two");
}
