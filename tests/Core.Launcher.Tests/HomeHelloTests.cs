using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Home's greeting and the cards of the builds played last.</summary>
public sealed class HomeHelloTests
{
    private static readonly HelloFacts Usual = new(HasBuild: true, Playing: false, NeedsFix: false, LastGame: null, StreakDays: 0, PlayedToday: false, ServersReady: 0);

    [Theory]
    [InlineData("Player", false, "Welcome back, Player")]
    [InlineData("Player", true, "Welcome to Core, Player")]
    [InlineData("", false, "Welcome back")]
    [InlineData("  ", true, "Welcome to Core")]
    public void ItGreetsWithThePlayerNameOrNone(string player, bool newHere, string greeting) => Assert.Equal(greeting, HomeHello.Greet(player, newHere));

    [Fact]
    public void TheLineSaysWhatIsTrue()
    {
        Assert.Equal("Pick a build and press Play.", HomeHello.Say(Usual));
        Assert.Equal("Your server is ready.", HomeHello.Say(Usual with { ServersReady = 1 }));
        Assert.Equal("Your 3 servers are ready.", HomeHello.Say(Usual with { ServersReady = 3 }));
        Assert.Equal("You've played 4 days in a row.", HomeHello.Say(Usual with { StreakDays = 4, PlayedToday = true, ServersReady = 3 }));
        Assert.Equal("4 days in a row. Play today to keep it going.", HomeHello.Say(Usual with { StreakDays = 4 }));
        Assert.Equal("Pick a build and press Play.", HomeHello.Say(Usual with { StreakDays = 1, PlayedToday = true }));
        Assert.StartsWith("One thing to put right first", HomeHello.Say(Usual with { NeedsFix = true, StreakDays = 4 }));
        Assert.Equal("Have a good match.", HomeHello.Say(Usual with { Playing = true, NeedsFix = true }));
        Assert.StartsWith("Add your Fortnite folder", HomeHello.Say(Usual with { HasBuild = false, NeedsFix = true }));
    }

    [Theory]
    [InlineData(1, 1, 1, "You won your last match, with 1 elimination.")]
    [InlineData(1, 0, 1, "You won your last match.")]
    [InlineData(0, 7, 1, "7 eliminations in your last match.")]
    [InlineData(1, 14, 3, "Last time: 3 matches, 1 win, 14 eliminations.")]
    [InlineData(0, 0, 1, "Pick a build and press Play.")]
    [InlineData(0, 0, 0, "Pick a build and press Play.")]
    [InlineData(-2, -9, -5, "Pick a build and press Play.")]
    public void AResultIsOnlySaidWhenTheNumbersSayIt(long wins, long eliminations, long matches, string line) =>
        Assert.Equal(line, HomeHello.Say(Usual with { LastGame = new PlayerStats(wins, eliminations, matches) }));

    [Fact]
    public void TheBuildsPlayedLastComeFirstThenTheChosenOne()
    {
        BuildSettings[] builds = [.. new[] { "a", "b", "c", "d" }.Select(name => new BuildSettings { Name = name })];
        var day = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(["c", "a", "b", "d"], HomeHello.Order(builds, new Dictionary<string, DateTimeOffset>(), "c").Select(build => build.Name));
        Assert.Equal(["d", "b", "c", "a"], HomeHello.Order(builds, new Dictionary<string, DateTimeOffset> { ["b"] = day, ["d"] = day.AddHours(1), ["gone"] = day }, "c").Select(build => build.Name));
    }

    [Theory]
    [InlineData("2026-12-30T00:10:00+01:00", "Played today")]
    [InlineData("2026-12-30T23:00:00+01:00", "Played today")]
    [InlineData("2026-12-29T23:50:00+01:00", "Played yesterday")]
    [InlineData("2026-12-17T12:00:00+01:00", "Played 13 days ago")]
    [InlineData("2026-12-12T12:00:00+01:00", "Played 12 Dec")]
    [InlineData("2025-12-12T12:00:00+01:00", "Played 12 Dec 2025")]
    [InlineData("2027-01-02T12:00:00+01:00", "Played today")]
    public void TheDayIsThePlayersOwn(string last, string said) =>
        Assert.Equal(said, HomeHello.When(DateTimeOffset.Parse(last, System.Globalization.CultureInfo.InvariantCulture), new DateTimeOffset(2026, 12, 30, 1, 0, 0, TimeSpan.FromHours(1))));

    [Theory]
    [InlineData(672, 500, 3)]
    [InlineData(552, 377, 2)]
    [InlineData(452, 340, 2)]
    [InlineData(452, 200, 0)]
    [InlineData(2000, 900, 3)]
    [InlineData(150, 900, 0)]
    public void OnlyWholeCardsThatTouchNothing(double width, double height, int cards) => Assert.Equal(cards, JumpBackIn.Fit(width, height));

    [Fact]
    public void WhenABuildWasPlayedIsKeptAndAnOldLookFileStillOpens()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("look.json");
        File.WriteAllText(path, """{ "Theme": "lava", "LastPlayed": null }""");
        var look = new LookStore(path);
        Assert.Empty(look.Current.LastPlayed);
        var day = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        look.Change(settings => settings.LastPlayed["Fortnite 14.60"] = day);
        Assert.Equal(day, new LookStore(path).Current.LastPlayed["Fortnite 14.60"]);
    }

    [Fact]
    public void ALoadingGameIsNotAMatchYet()
    {
        Assert.Equal(GameWindows.LoadingText, HomeHello.Say(Usual with { Playing = true, Loading = true }));
        Assert.Equal("Have a good match.", HomeHello.Say(Usual with { Playing = true }));
    }
}
