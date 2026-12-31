using System.Windows;

namespace Core.Launcher.Tests;

/// <summary>The rules behind what Corey does: free ways through the air, where he comes down, what counts as petting, where he looks.</summary>
public sealed class TricksTests
{
    private static readonly Size Window = new(1180, 820);
    private static readonly Ledge Bar = new("home.bar", 730, 251, 895);

    // Home: the menu, the build's name, the box of states, the bar's fields and Play.
    private static readonly Rect[] Home = [new(20, 80, 150, 210), new(20, 660, 150, 130), new(214, 645, 274, 70), new(922, 75, 212, 210), new(230, 744, 690, 40), new(947, 728, 204, 68)];

    [Fact]
    public void InTheSmallWindowItComesDownBetweenTheCardsAndTheBoxOfStates()
    {
        // 1060 x 595 with two cards: every way in from a side goes over something.
        Rect[] home = [new(20, 80, 150, 210), new(212, 10, 276, 56), new(212, 111, 372, 128), new(214, 420, 274, 70), new(784, 60, 248, 312), new(230, 515, 580, 40), new(826, 505, 206, 64)];
        var ledge = new Ledge("home.bar", 505, 610, 760);
        var way = Flights.Bus(ledge, 700, 3, new Size(1060, 595), home);
        Assert.NotNull(way);
        Assert.Equal(way.Value.In.From.X, way.Value.In.To.X);
        Assert.True(Flights.IsFree(way.Value.In, 78, 162, home) && Flights.IsFree(way.Value.Out, 78, 162, home));
    }

    [Fact]
    public void TheBusFindsAWayPastEverythingOnHome()
    {
        for (var x = Bar.Left; x <= Bar.Right; x += 23)
        {
            var way = Flights.Bus(Bar, x, 3, Window, Home);
            Assert.NotNull(way);
            var (come, go, left) = way.Value;
            Assert.True(Flights.IsFree(come, 78, 162, Home) && Flights.IsFree(go, 78, 162, Home));
            // It leaves from straight above where it stopped, and that lift is free as well.
            Assert.Equal(come.To.X, go.From.X);
            Assert.InRange(come.To.Y - go.From.Y, 0, 48);
            Assert.True(Flights.IsFree(new Way(come.To, go.From), 78, 162, Home));
            var sky = Flights.Sky(go.From, 3, Window, Home);
            Assert.True(sky.Left <= go.From.X - 73 && sky.Right >= go.From.X + 73 && !Home.Any(sky.IntersectsWith), $"{sky}");
            // It never turns round, and he gets on somewhere on his own edge. Straight down is right too: whether anything is
            // covered is asked above, for every step (and in TrickPictures on the real page, with the cards and the box of states whole).
            Assert.True(left ? come.From.X >= come.To.X && go.To.X <= go.From.X : come.From.X <= come.To.X && go.To.X >= go.From.X);
            Assert.InRange(come.To.X + (left ? 1 : -1) * 36, Bar.Left, Bar.Right);
        }

        // Down from the side when he stands in the open: level at the end, never below the bar.
        var open = Flights.Bus(Bar, 760, 3, Window, Home)!.Value;
        Assert.Equal(727 - 120, open.In.From.Y);
        Assert.All(Enumerable.Range(0, 101), part => Assert.True(open.In.At(part / 100d).Y <= 727.001));
        Assert.InRange(open.In.At(0.9).Y, 725, 727);
        var climbs = Way.Climbing(new Point(0, 600), new Point(500, 400));
        Assert.Equal((598, 550, 400), (climbs.At(0.1).Y, climbs.At(0.5).Y, climbs.At(1).Y));
        Assert.Null(Flights.Bus(Bar, 600, 3, Window, [new Rect(0, 600, 1180, 60)]));
    }

    [Fact]
    public void TheGliderComesFromAboveAndOverNothing()
    {
        var random = new Random(5);
        for (var x = 565d; x <= 860; x += 20)
        {
            var way = Flights.Glide(new Point(x, 730), 3, Window, Home, random);
            Assert.NotNull(way);
            Assert.True(way.Value.From.Y < 0 && way.Value.To == new Point(x, 730) && Flights.IsFree(way.Value, 75, 159, Home));
        }

        // Beside the name there is room for him, but not for the wing.
        Assert.Null(Flights.Glide(new Point(530, 730), 3, Window, Home, random));
        Assert.Null(Flights.Glide(new Point(600, 730), 3, Window, [new Rect(0, 300, 1180, 20)], random));
    }

    [Fact]
    public void ThrownHeAlwaysComesDownOnAPlaceOrOnTheLowerEdge()
    {
        var random = new Random(9);
        Ledge[] ledges = [Bar, new("shelf", 400, 600, 900)];
        var room = new Rect(36, 72, 1108, 748);
        for (var turn = 0; turn < 500; ++turn)
        {
            var from = new Point(random.Next(36, 1144), random.Next(72, 800));
            var toss = Toss.Plan(from, new Vector(random.Next(-5000, 5000), random.Next(-5000, 5000)), room, ledges);
            Assert.Equal(from, toss.Points[0]);
            Assert.InRange(toss.Bounces.Count, 0, Toss.MostBounces);
            Assert.All(toss.Points, point => Assert.True(point.X >= room.Left && point.X <= room.Right && point.Y >= Math.Min(room.Top, from.Y) && point.Y <= room.Bottom));
            if (toss.Ledge is { } ledge)
            {
                Assert.Equal(ledge.Y, toss.End.Y);
                Assert.InRange(toss.End.X, ledge.Left, ledge.Right);
            }
            else
            {
                Assert.Equal(room.Bottom, toss.End.Y);
            }
        }

        // Against the right side: he comes back from it.
        var back = Toss.Plan(new Point(900, 400), new Vector(1800, -300), room, [Bar]);
        Assert.NotEmpty(back.Bounces);
        Assert.True(back.End.X < room.Right);
    }

    [Fact]
    public void OnlyAFastHandThrows()
    {
        (double, Point)[] fast = [(0, new(0, 0)), (20, new(30, 0)), (40, new(60, 0))];
        Assert.Equal(1500, Toss.Speed(fast, 45).X, 3);
        // Moved, then held still: that is putting down.
        Assert.Equal(0, Toss.Speed(fast, 400).Length);
        Assert.Equal(0, Toss.Speed([(40, new(60, 0))], 45).Length);
        Assert.True(Toss.Speed([(0, new(0, 0)), (40, new(8, 0))], 45).Length < Toss.Fast);
    }

    [Fact]
    public void BackAndForthIsPettingAndPassingByIsNot()
    {
        var petting = new Petting();
        for (var x = 0; x <= 70; x += 5)
        {
            Assert.False(petting.Move(x, x * 4));
        }

        petting.Forget();
        var petted = Enumerable.Range(0, 60).Select(step => petting.Move(35 + 20 * Math.Sin(step / 3d), 1000 + step * 25)).ToArray();
        Assert.Contains(true, petted);
        Assert.False(petted[0]);

        // A trembling hand, and very slow strokes.
        petting.Forget();
        Assert.All(Enumerable.Range(0, 100), step => Assert.False(petting.Move(35 + step % 2 * 4, 5000 + step * 16)));
        petting.Forget();
        Assert.All(Enumerable.Range(0, 40), step => Assert.False(petting.Move(step % 2 * 40, 9000 + step * 900)));
    }

    [Theory]
    [InlineData(100, 0, "gaze_right")]
    [InlineData(-100, 0, "gaze_left")]
    [InlineData(0, -100, "gaze_up")]
    [InlineData(0, 100, "gaze_down")]
    [InlineData(-80, -80, "gaze_upleft")]
    [InlineData(80, -80, "gaze_upright")]
    [InlineData(900, 0, "idle")]
    [InlineData(2, 2, "idle")]
    public void HisEyesFollowTheMouseWhenItIsNear(double x, double y, string animation)
    {
        Assert.Equal(animation, Gaze.At(new Point(500, 500), new Point(500 + x, 500 + y)));
        Assert.Equal("idle", Gaze.At(new Point(500, 500), null));
    }

    [Fact]
    public void HeadphonesOnlyWhileTheMusicIsHeard()
    {
        var mind = new CoreyMind(new Random(2));
        var around = new Around(0, false, false, false, false, "idle");
        Assert.All(Enumerable.Range(0, 400), _ => Assert.NotEqual("headphones", mind.Next(around).Animation));
        Assert.InRange(Enumerable.Range(0, 400).Count(_ => mind.Next(around with { Music = true }).Animation == "headphones"), 40, 140);
    }

    [Fact]
    public void PastimesAreRareAndNeverTheSameTwice()
    {
        var pastimes = new Pastimes(new Random(4));
        Assert.False(pastimes.IsDue(5000));
        var (last, at) = ("", 5000d);
        var seen = new HashSet<string>();
        for (var now = 6000d; now < 4 * 3600_000; now += 1000)
        {
            if (pastimes.Next(now, Pastimes.All) is { } pastime)
            {
                Assert.NotEqual(last, pastime.Name);
                Assert.InRange(now - at, Pastimes.AtLeast - 1000, Pastimes.AtMost + 1000);
                (last, at) = (pastime.Name, now);
                seen.Add(last);
            }
        }

        Assert.Equal(Pastimes.All.Count, seen.Count);
        // With room for one only, not that one again and again.
        var only = new Pastimes(new Random(4));
        only.IsDue(0);
        Assert.Equal("chest", only.Next(200_000, [Pastimes.Chest])!.Name);
        Assert.Null(only.Next(900_000, [Pastimes.Chest]));

        var hooked = Enumerable.Range(0, 600).Select(_ => pastimes.Catch(true)).CountBy(name => name).ToDictionary();
        Assert.True(hooked["fish"] > hooked["fish_boot"] && hooked["fish_boot"] > hooked["fish_llama"] && hooked["fish_llama"] > 20);
    }

    [Fact]
    public void APastimeTakesOnlyRoomNothingElseHas()
    {
        for (var x = Bar.Left; x <= Bar.Right; x += 37)
        {
            foreach (var pastime in Pastimes.All.Where(pastime => pastime != Pastimes.Peek))
            {
                if (Pastimes.Place(pastime, Bar, x, 3, Home) is { } at)
                {
                    var box = new Rect(at - pastime.Left * 3, 730 - pastime.Up * 3, (pastime.Left + pastime.Right) * 3, pastime.Up * 3 - 1);
                    Assert.True(at >= Bar.Left && at <= Bar.Right && !Home.Any(box.IntersectsWith), $"{pastime.Name} {at}");
                }
            }
        }

        // The line would hang over the fields all along the bar; the ramp has room.
        Assert.Null(Pastimes.Place(Pastimes.Fish, Bar, 700, 3, Home));
        Assert.Equal(700, Pastimes.Place(Pastimes.Ramp, Bar, 700, 3, Home));
        Assert.Null(Pastimes.Place(Pastimes.Ramp, new Ledge("small", 500, 300, 310), 305, 3, []));

        var side = Pastimes.Side(Window, new Point(800, 730), 3, Home, new Random(1));
        Assert.NotNull(side);
        Assert.True(side.Value.Out.X > Window.Width && side.Value.In.X < Window.Width);
    }

    [Fact]
    public void AtNightAFireComesBeforeSleep()
    {
        Assert.Equal([true, true, true, false, false], new[] { 23, 0, 5, 6, 22 }.Select(hour => CoreyMind.IsNight(new DateTime(2027, 1, 1, hour, 30, 0))));
        var mind = new CoreyMind(new Random(6));
        var night = new Around(300, false, false, true, false, "idle", Fire: 420);
        var before = "";
        var fires = 0;
        for (var turn = 0; turn < 500; ++turn)
        {
            var doing = mind.Next(night);
            if (doing.Animation == "campfire")
            {
                Assert.Equal(420, doing.At);
                Assert.DoesNotContain(before, new[] { "sleep", "campfire" });
                ++fires;
            }
            else if (before == "campfire")
            {
                Assert.Equal("sleep", doing.Animation);
            }

            before = doing.Animation;
        }

        Assert.InRange(fires, 40, 130);
        Assert.DoesNotContain("campfire", Enumerable.Range(0, 300).Select(_ => mind.Next(night with { Night = false }).Animation));
        Assert.DoesNotContain("campfire", Enumerable.Range(0, 300).Select(_ => mind.Next(night with { Fire = null }).Animation));
    }

    [Fact]
    public void HeTakesADropByItsHeight()
    {
        Assert.Equal(["drop_small", "drop_small", "drop_middle", "drop_middle", "drop_high", "drop_high"], new double[] { 0, 89, 90, 259, 260, 700 }.Select(height => Drops.Reaction(height, false)));
        Assert.Equal("drop_high", Drops.Reaction(5, thrown: true));

        var drops = new Drops(new Random(8));
        var words = Enumerable.Range(0, 1000).Select(_ => drops.Say()).OfType<string>().ToArray();
        Assert.InRange(words.Length, 200, 300);
        Assert.All(words.Zip(words.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HeSitsDownEveryMinuteOrTwoForAWhile(bool edge)
    {
        // Home has no edge for his legs: there it is the ground.
        for (var seed = 0; seed < 40; ++seed)
        {
            var sitting = new Sitting(new Random(seed));
            var (now, up, last) = (0d, 0d, "");
            for (var rest = 0; rest < 10; ++rest)
            {
                while (!sitting.IsDue(now))
                {
                    now += 500;
                }

                Assert.InRange(now - up, 0, Sitting.UpAtMost + 500);
                sitting.SitDown(now);
                Assert.InRange(sitting.Until - now, Sitting.AtLeast, Sitting.AtMost);
                while (now < sitting.Until)
                {
                    var next = sitting.Next(edge, now);
                    Assert.True(Sitting.IsSitting(next.Animation) && next.Animation.StartsWith(edge ? "sit" : "ground") && next.Animation != last, next.Animation);
                    last = next.Animation;
                    now += 5000;
                }

                (up, now) = (sitting.Until, sitting.Until);
            }

            // Got up by a click: not down again at once.
            sitting.SitDown(now);
            sitting.GetUp(now + 1000);
            Assert.False(sitting.IsDue(now + 1000 + Sitting.UpAtLeast - 1));
            Assert.True(sitting.IsDue(now + 1000 + Sitting.UpAtMost));
        }
    }
}
