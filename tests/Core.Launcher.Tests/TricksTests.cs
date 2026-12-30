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
    public void TheBusFindsAWayPastEverythingOnHome()
    {
        for (var x = Bar.Left; x <= Bar.Right; x += 23)
        {
            var way = Flights.Bus(Bar, x, 3, Window, Home);
            Assert.NotNull(way);
            var (come, go, left) = way.Value;
            Assert.True(Flights.IsFree(come, 78, 162, Home) && Flights.IsFree(go, 78, 162, Home));
            Assert.Equal(come.To, go.From);
            // It never turns round, and he gets on somewhere on his own edge.
            Assert.True(left ? come.From.X > come.To.X && go.To.X <= go.From.X : come.From.X < come.To.X && go.To.X >= go.From.X);
            Assert.InRange(come.To.X + (left ? 1 : -1) * 36, Bar.Left, Bar.Right);
        }

        // Along the bar when he stands in the open.
        Assert.Equal(729 - 2, Flights.Bus(Bar, 760, 3, Window, Home)!.Value.In.From.Y);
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
        var around = new Around(0, false, false, false, false, false, "idle");
        Assert.All(Enumerable.Range(0, 400), _ => Assert.NotEqual("headphones", mind.Next(around).Animation));
        Assert.InRange(Enumerable.Range(0, 400).Count(_ => mind.Next(around with { Music = true }).Animation == "headphones"), 40, 140);
    }
}
