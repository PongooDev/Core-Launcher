using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Settings;
using Microsoft.Extensions.Time.Testing;

namespace Core.Launcher.Tests;

/// <summary>Which look belongs to which build and day, what goes together, the llama's place, and what he says after a match.</summary>
public sealed class WardrobeTests
{
    [Theory]
    [InlineData("1.7.2", "s1")]
    [InlineData("1.10", "s1")]
    [InlineData("1.11", "s2")]
    [InlineData("2.5", "s2")]
    [InlineData("3.0", "s3")]
    [InlineData("4.1", "s4")]
    [InlineData("5.10", "s5")]
    [InlineData("6.21", "s6")]
    [InlineData("7.40", "s7")]
    [InlineData("8.51", "s8")]
    [InlineData("9.41", "s9")]
    [InlineData("10.40", "s10")]
    [InlineData("11.31", "s11")]
    [InlineData("12.61", "s12")]
    [InlineData("13.40", "s13")]
    [InlineData("14.60", "s14")]
    [InlineData("15.10", "s15")]
    [InlineData("16.00", "s16")]
    [InlineData("16.10", "s16")]
    [InlineData("16.20", "s16")]
    [InlineData("16.30", "s16")]
    [InlineData("16.40", "s16")]
    [InlineData("99.0", "plain")]
    [InlineData(null, "plain")]
    public void EveryBuildHasItsSeasonsLook(string? version, string look) => Assert.Equal(look, Wardrobe.SeasonLook(version is null ? null : Version.Parse(version)));

    [Fact]
    public void EveryBuildCoreKnowsHasALook()
    {
        foreach (var field in typeof(KnownBuilds).GetFields().Where(field => field.IsLiteral && field.FieldType == typeof(int) && field.Name.StartsWith("Fortnite")))
        {
            if (Version.TryParse(KnownBuilds.VersionOf((int)field.GetRawConstantValue()!), out var version))
            {
                Assert.True(Wardrobe.SeasonLook(version) != "plain", $"{field.Name} ({version})");
            }
        }
    }

    [Fact]
    public void HeFollowsTheSelectedBuildUntilSomethingIsPicked()
    {
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        var build = new Version(12, 41);
        var wardrobe = new Wardrobe(look, () => build);
        var changes = 0;
        wardrobe.Changed += () => ++changes;
        Assert.Equal(["suit", "shades"], wardrobe.Pieces);
        Assert.Equal("idle_s12", wardrobe.Idle);

        build = new Version(13, 0);
        wardrobe.Refresh();
        Assert.Equal((1, "idle_s13"), (changes, wardrobe.Idle));

        // Not his yet: nothing happens.
        wardrobe.Choose("streak30");
        Assert.True(look.Current.MatchSeason);

        look.Change(settings => settings.Unlocked.AddRange(["streak3", "streak14", "streak30"]));
        wardrobe.Choose("streak30");
        wardrobe.Choose("streak14");
        Assert.Equal(["crown", "cape", "capeclasp"], wardrobe.Pieces);
        // Two hats don't go on one head.
        wardrobe.Choose("streak3");
        Assert.Equal(["cape", "capeclasp", "cap"], wardrobe.Pieces);
        wardrobe.Choose("streak3");
        wardrobe.Choose("streak14");
        Assert.Equal((0, "idle", false), (wardrobe.Pieces.Count, wardrobe.Idle, look.Current.MatchSeason));

        wardrobe.MatchSeason(true);
        Assert.Equal("idle_s13", wardrobe.Idle);
    }

    [Theory]
    [InlineData("newyear", "2026-12-31", true)]
    [InlineData("newyear", "2027-01-02", true)]
    [InlineData("newyear", "2027-01-03", false)]
    [InlineData("winterfest", "2026-12-26", true)]
    [InlineData("winterfest", "2026-12-27", false)]
    [InlineData("winterfest", "2026-12-14", false)]
    [InlineData("easter", "2027-03-28", true)]
    [InlineData("easter", "2027-03-25", true)]
    [InlineData("easter", "2027-04-01", false)]
    [InlineData("halloween", "2027-10-31", true)]
    [InlineData("birthday", "2027-10-31", false)]
    [InlineData("corebirthday", "2027-06-13", true)]
    [InlineData("corebirthday", "2027-06-16", false)]
    [InlineData("corebirthday", "2027-08-01", false)]
    [InlineData("corebirthday", "2027-10-18", true)]
    [InlineData("corebirthday", "2027-10-21", false)]
    public void HolidaysAreOnTheirDays(string id, string day, bool on) => Assert.Equal(on, Wardrobe.IsOn(CoreySheet.Shared.Looks[id], DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("winterfest", "2026-12-30", "15 to 26 December")]
    [InlineData("newyear", "2026-12-30", "31 December to 2 January")]
    [InlineData("summer", "2026-12-30", "1 July to 15 August")]
    [InlineData("easter", "2026-12-30", "25 to 31 March")]
    [InlineData("easter", "2027-03-31", "25 to 31 March")]
    [InlineData("easter", "2027-04-01", "13 to 19 April")]
    [InlineData("corebirthday", "2026-12-30", "13 to 15 June and 18 to 20 October")]
    [InlineData("birthday", "2026-12-30", null)]
    public void AHolidaysDatesAreSaid(string id, string today, string? dates) => Assert.Equal(dates, Wardrobe.Dates(CoreySheet.Shared.Looks[id], DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void AHolidaysOutfitIsGivenOnceAndKept()
    {
        using var folder = new TempFolder();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 10, 31, 12, 0, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.Utc);
        var look = new LookStore(folder.Combine("look.json"));
        var wardrobe = new Wardrobe(look, () => null, time);

        Assert.Equal(["halloween"], wardrobe.GiveToday());
        Assert.Empty(wardrobe.GiveToday());
        // It is given, not put on: he keeps to the season until the player picks it.
        Assert.True(look.Current.MatchSeason);
        time.Advance(TimeSpan.FromDays(30));
        Assert.Empty(wardrobe.GiveToday());
        Assert.True(wardrobe.Items().Single(item => item.Id == "halloween").Owned);
        time.Advance(TimeSpan.FromDays(20));
        Assert.Equal(["winterfest"], wardrobe.GiveToday());
    }

    [Fact]
    public void TheSecretIsNotGivenAwayAndTheLlamaCanStayHome()
    {
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        var wardrobe = new Wardrobe(look, () => null);
        Assert.DoesNotContain(wardrobe.Items(), item => item.Id == Wardrobe.Secret);
        var llama = wardrobe.Items()[^1];
        Assert.Equal((Wardrobe.Llama, false, 60), (llama.Id, llama.Owned, llama.Days));

        look.Change(settings => settings.Unlocked.AddRange([Wardrobe.Secret, Wardrobe.Llama]));
        Assert.Contains(wardrobe.Items(), item => item.Id == Wardrobe.Secret);
        Assert.True(wardrobe.Items()[^1].Worn);
        wardrobe.Choose(Wardrobe.Llama);
        Assert.False(wardrobe.Items()[^1].Worn);
        Assert.True(look.Current.MatchSeason);
    }

    [Fact]
    public void TheLlamaStaysBesideHimOnHisEdge()
    {
        for (var left = 0d; left <= 60; left += 20)
        {
            for (var corey = left; corey <= 300; corey += 7)
            {
                var place = CoreyPet.Place(left, 300, corey, null);
                Assert.True(place is { } x && x >= left && x <= 300 && Math.Abs(x - corey) >= CoreyPet.Near, $"{left} {corey} {place}");
            }
        }

        Assert.Null(CoreyPet.Place(100, 140, 120, null));
        // The bar on Home is short: it comes closer, and stays there.
        Assert.Equal(100, CoreyPet.Place(100, 230, 165, null));
        Assert.Equal(230, CoreyPet.Place(100, 230, 165, 230));
        // Near enough: it doesn't move with his every step.
        Assert.Equal(220, CoreyPet.Place(0, 400, 140, 220));
        Assert.Equal(CoreyPet.Beside + 20, CoreyPet.Place(0, 400, 20, 390));
    }

    [Fact]
    public void AfterAMatchHeOnlySaysWhatHeKnows()
    {
        var (random, before, hour) = (new Random(1), new PlayerStats(4, 100, 50), TimeSpan.FromHours(1));
        AfterMatch? Says(PlayerStats? after, TimeSpan? played = null) => AfterMatch.From(before, after, played ?? hour, random);

        Assert.True(Says(new(5, 107, 51)) is { Confetti: > 100 });
        Assert.Contains("2 wins", Says(new(6, 107, 53))!.Text);
        Assert.Equal("7 eliminations. Nice.", Says(new(4, 107, 51))!.Text);
        Assert.Equal("12 eliminations. Wow.", Says(new(4, 112, 51))!.Text);
        Assert.Equal(0, Says(new(4, 100, 51))!.Confetti);
        // No numbers, or ones that went backwards (another account, a reset): just hello, and nothing when it wasn't played.
        Assert.Equal("wave", Says(null)!.Animation);
        Assert.Equal(0, Says(new(0, 0, 0))!.Confetti);
        Assert.Null(Says(null, TimeSpan.FromSeconds(20)));
        Assert.Null(AfterMatch.From(null, new(9, 9, 9), TimeSpan.FromSeconds(20), random));
    }
}
