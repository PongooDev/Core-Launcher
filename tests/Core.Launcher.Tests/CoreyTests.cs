using System.Windows;
using Core.Launcher.Hosting.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Core.Launcher.Tests;

/// <summary>Corey's rules without a window: the streak, the party, where he may stand, and that his clock really stops.</summary>
public sealed class CoreyTests
{
    [Fact]
    public void AStreakCountsADayOnceAndEndsAfterAMissedOne()
    {
        using var folder = new TempFolder();
        var time = At(2026, 3, 1, 20);
        var streak = new Streak(new LookStore(folder.Combine("look.json")), time);
        Assert.Equal((0, false), (streak.Days, streak.Today));

        streak.GameStarted();
        streak.GameStarted();
        Assert.Equal((1, true), (streak.Days, streak.Today));

        // Ten minutes past midnight is the next day.
        time.Advance(TimeSpan.FromHours(4) + TimeSpan.FromMinutes(10));
        Assert.Equal((1, false), (streak.Days, streak.Today));
        streak.GameStarted();
        Assert.Equal(2, streak.Days);

        // The day after without a game it still stands; the day after that it is gone.
        time.Advance(TimeSpan.FromDays(1));
        Assert.Equal(2, streak.Days);
        time.Advance(TimeSpan.FromDays(1));
        Assert.Equal((0, 2), (streak.Days, streak.Best));
        streak.GameStarted();
        Assert.Equal((1, 2), (streak.Days, streak.Best));
    }

    [Fact]
    public void AStreakSurvivesARestartAndYearsEnd()
    {
        using var folder = new TempFolder();
        var time = At(2026, 12, 31, 12);
        new Streak(new LookStore(folder.Combine("look.json")), time).GameStarted();
        time.Advance(TimeSpan.FromDays(1));
        var streak = new Streak(new LookStore(folder.Combine("look.json")), time);
        streak.GameStarted();
        Assert.Equal(2, streak.Days);
    }

    [Fact]
    public void ALostStreakIsToldOnceAndKeepsItsOutfits()
    {
        using var folder = new TempFolder();
        var time = At(2026, 3, 1, 12);
        var look = new LookStore(folder.Combine("look.json"));
        var streak = new Streak(look, time);
        var news = new List<(CoreyNews, string)>();
        streak.News += (what, detail) => news.Add((what, detail));
        for (var day = 0; day < 3; ++day)
        {
            streak.GameStarted();
            time.Advance(TimeSpan.FromDays(1));
        }

        Assert.Contains((CoreyNews.OutfitUnlocked, "streak3"), news);
        streak.Check();
        Assert.Equal(3, streak.Days);
        time.Advance(TimeSpan.FromDays(4));
        news.Clear();
        streak.Check();
        streak.Check();
        Assert.Equal([(CoreyNews.StreakLost, "3")], news);
        Assert.Equal(["streak3"], look.Current.Unlocked);
        Assert.Equal(3, streak.Best);
    }

    [Fact]
    public void EveryGiftComesOnItsDayAndOnlyOnce()
    {
        using var folder = new TempFolder();
        var time = At(2026, 1, 1, 12);
        var look = new LookStore(folder.Combine("look.json"));
        var streak = new Streak(look, time);
        var gifts = new List<(int, string)>();
        streak.News += (what, detail) =>
        {
            if (what == CoreyNews.OutfitUnlocked)
            {
                gifts.Add((streak.Days, detail));
            }
        };
        for (var day = 0; day < 61; ++day)
        {
            streak.GameStarted();
            time.Advance(TimeSpan.FromDays(1));
        }

        Assert.Equal(Streak.Gifts, gifts);
    }

    [Fact]
    public void AClockPutBackNeitherCountsNorBlocksTheStreak()
    {
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        look.Change(saved => (saved.StreakDays, saved.StreakDay) = (5, new DateOnly(2030, 1, 1)));
        var time = At(2026, 3, 1, 12);
        var streak = new Streak(look, time);
        streak.GameStarted();
        Assert.Equal(5, streak.Days);
        time.Advance(TimeSpan.FromDays(1));
        streak.GameStarted();
        Assert.Equal(6, streak.Days);
    }

    [Fact]
    public void AClickDuringAPartyDoesNotStartItAgain()
    {
        var party = new CoreyParty(new Random(1));
        Assert.True(party.Click(1000, out _));
        var ends = party.Ends;
        Assert.InRange(ends - 1000, 14000, 16000);
        Assert.False(party.Click(6000, out var secret));
        Assert.Equal((ends, false), (party.Ends, secret));
        Assert.False(party.IsOver(ends - 100));
        Assert.True(party.IsOver(ends));
        party.Stop();
        Assert.True(party.Click(ends + 5000, out _));
    }

    [Fact]
    public void TheDanceChangesOnTheBeatAndNeverRepeatsAtOnce()
    {
        var party = new CoreyParty(new Random(7));
        party.Click(500, out _);
        var dances = new List<string>();
        for (var now = 501d; now < party.Ends; now = party.NextDance(now) + 1)
        {
            dances.Add(party.Dance(now));
        }

        Assert.Equal(8, dances.Count);
        Assert.All(dances.Zip(dances.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
    }

    [Fact]
    public void TenFastClicksFindTheSecretAndSlowOnesDoNot()
    {
        var slow = new CoreyParty(new Random(1));
        for (var click = 0; click < 30; ++click)
        {
            slow.Click(click * 700, out var found);
            Assert.False(found);
        }

        var fast = new CoreyParty(new Random(1));
        var secrets = Enumerable.Range(0, 14).Count(click => fast.Click(click * 200, out var found) && found);
        Assert.Equal(1, secrets);
        Assert.True(fast.Secret);
    }

    [Fact]
    public void HeStandsOnlyWhereNothingIsCovered()
    {
        var edge = new Ledge("bar", 500, 100, 700);
        Rect button = new(300, 450, 80, 30), below = new(100, 501, 600, 40), high = new(100, 300, 600, 100);
        var free = CoreyPlaces.Free(edge, [button, below, high], 3);
        Assert.Equal([(139d, 261d), (440d, 661d)], free.Select(part => (part.Left, part.Right)));
        Assert.Empty(CoreyPlaces.Free(edge, [new Rect(0, 440, 900, 40)], 3));
        Assert.Empty(CoreyPlaces.Free(new Ledge("small", 500, 0, 60), [], 3));
        Assert.Empty(CoreyPlaces.Seats(free[0], [button, below], 3));
        Assert.Equal(free[0], Assert.Single(CoreyPlaces.Seats(free[0], [button], 3)));
        // A label under a part of the edge: he sits beside it.
        Assert.Equal([(139d, 159d), (241d, 261d)], CoreyPlaces.Seats(free[0], [new Rect(180, 510, 40, 14)], 3).Select(part => (part.Left, part.Right)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2)]
    [InlineData(2.25)]
    public void AtEveryScreenScaleHisPixelsAreWholeAndHisRoomIsWideEnough(double scale)
    {
        var unit = SpriteView.UnitFor(3, scale);
        Assert.Equal(Math.Round(unit * scale), unit * scale, 9);
        Assert.InRange(unit, 2.6, 3.4);
        var ledge = CoreyPlaces.Free(new Ledge("bar", 500, 100, 400), [], unit)[0];
        // His box, from 11 of his pixels left of his feet to 13 right of them, stays on the edge.
        Assert.True(ledge.Left - 11 * unit >= 100 && ledge.Right + 13 * unit <= 400.001);
    }

    [Fact]
    public void LetGoHeFallsOnTheEdgeBelow()
    {
        Ledge shelf = new("shelf", 300, 100, 400), floor = new(CoreyPlaces.Floor, 800, 200, 1100);
        Assert.Equal(shelf, CoreyPlaces.Nearest([floor, shelf], new Point(250, 100)));
        Assert.Equal(floor, CoreyPlaces.Nearest([floor, shelf], new Point(250, 500)));
        Assert.Equal(floor, CoreyPlaces.Nearest([floor, shelf], new Point(900, 100)));
    }

    [Fact]
    public void HeSleepsAtNightBuildsDuringUpdatesAndKeepsToHisRoom()
    {
        var mind = new CoreyMind(new Random(3));
        var plain = new Around(0, false, false, false, false, "idle");
        for (var turn = 0; turn < 200; ++turn)
        {
            var doing = mind.Next(plain);
            Assert.False(doing.Walk || doing.Hop || doing.Animation is "treadmill" or "sleep" || doing.Animation.StartsWith("sit"), doing.ToString());
            Assert.Equal("build", mind.Next(plain with { Updating = true, Night = true }).Animation);
        }

        Assert.InRange(Enumerable.Range(0, 200).Count(_ => mind.Next(plain with { Night = true }).Animation == "sleep"), 130, 190);
    }

    [Fact]
    public void TheClockStandsStillWhilePausedAndSleepsWhenNothingIsDue()
    {
        var clock = new CoreyClock();
        var actor = new Ticker();
        clock.Add(actor);
        Assert.Equal((0, false), (actor.Updates, clock.Ticking));
        clock.Running = true;
        clock.Skip(1000);
        Assert.True(clock.Ticking);
        Assert.InRange(actor.Updates, 10, 14);

        clock.Running = false;
        var (updates, now) = (actor.Updates, clock.Now);
        Thread.Sleep(30);
        clock.Update();
        Assert.Equal((updates, now, false), (actor.Updates, clock.Now, clock.Ticking));

        actor.Rests = true;
        clock.Running = true;
        Assert.False(clock.Ticking);
    }

    [Fact]
    public void EveryAnimationHeUsesIsInTheSheet()
    {
        using var json = File.OpenRead(Path.Combine(Root(), "src", "Core.Launcher", "Assets", "Corey", "corey.json"));
        var sheet = CoreySheet.Parse(json);
        string[] used = ["idle", "look", "wave", "eat", "think", "sit", "sit_swing", "treadmill", "build", "sleep", "walk", "walk_left", "jump", "fall", "land", "carried", "cheer", "worried", "ride", "glide", "tumble", "bump", "bus_land", "bus_land_left", "bus_dip", "bus_dip_left", "bus_wall", "bus_wall_left", "ride_wait", "ride_wave", "ride_bounce", "ride_point", "sky_small", "sky_middle", "sky_big", "sky_bird", "petted", "carried_tight", "drop_small", "drop_middle", "drop_high", "stretch", "scratch", "one_leg", "knock",
            "ground_down", "ground", "ground_look", "ground_lean", "ground_yawn", "ground_doze", "ground_up", "sit_look", "sit_yawn", "sit_doze", "llama_sit", "pond", "pond_boot", "pond_llama", .. from kind in new[] { "bus", "bus_burn" } from swing in new[] { "-2", "-1", "+0", "+1", "+2" } from side in new[] { "", "_left" } select kind + swing + side, "headphones", "fish", "fish_boot", "fish_llama", "ramp", "chest", "bush_in", "bush", "bush_out", "peek", "campfire",
            "gaze_left", "gaze_right", "gaze_up", "gaze_upleft", "gaze_upright", "gaze_down", .. CoreyMind.Dances];
        Assert.All(used, name => Assert.True(sheet.Anims.ContainsKey(name), name));
        Assert.All(CoreyMind.Dances, name => Assert.Equal(CoreyParty.Beat, sheet.Anims[name].Length));
        Assert.All(Streak.Gifts.Where(gift => gift.Gift != "llama"), gift => Assert.Equal(gift.Days, sheet.Looks[gift.Gift].Days));
        Assert.All(sheet.Looks.Values, look =>
        {
            Assert.True(sheet.Anims.ContainsKey(look.Idle), look.Idle);
            Assert.All(look.Pieces, piece => Assert.True(sheet.Pieces.ContainsKey(piece), piece));
        });
        // The hard hat replaces his own hat while he builds; the scene is only there when the animation wants it.
        var worn = sheet.Worn(sheet.Anims["build"], ["crown", "cube", "shades"]);
        Assert.Equal([sheet.Pieces["shades"], sheet.Pieces["hardhat"]], worn);
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Core-Launcher.slnx")))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }

    private static FakeTimeProvider At(int year, int month, int day, int hour)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.Utc);
        return time;
    }

    private sealed class Ticker : IActor
    {
        public int Updates { get; private set; }

        public bool Rests { get; set; }

        public double Update(double now)
        {
            ++Updates;
            return Rests ? double.PositiveInfinity : now + 90;
        }
    }
}
