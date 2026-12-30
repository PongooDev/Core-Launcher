using System.Windows.Media;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>The look's own settings file, and themes that stay readable whatever colours the player picks.</summary>
public sealed class LookTests
{
    [Fact]
    public void AChangeIsSavedAtOnceAndAnnouncedOnce()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("Launcher", "look.json");
        var store = new LookStore(path);
        var changes = 0;
        store.Changed += () => ++changes;

        store.Change(look => (look.Music, look.MusicVolume, look.StreakDay) = (false, 7, new DateOnly(2026, 12, 30)));
        store.Change(look => look.Music = false);

        var again = new LookStore(path).Current;
        Assert.Equal((false, 1d, new DateOnly(2026, 12, 30)), (again.Music, again.MusicVolume, again.StreakDay!.Value));
        Assert.Equal(1, changes);
    }

    [Fact]
    public void ADamagedFileGivesTheDefaults()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("look.json");
        File.WriteAllText(path, "{ \"Theme\": ");
        string? logged = null;

        var look = new LookStore(path, line => logged = line).Current;

        Assert.Equal((LookSettings.DefaultTheme, true, true), (look.Theme, look.Music, look.Corey));
        Assert.Contains("look.json", logged);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0\0\0\0")]
    [InlineData("null")]
    public void ABluescreenDoesntCostTheStreak(string left)
    {
        using var folder = new TempFolder();
        var path = folder.Combine("look.json");
        new LookStore(path).Change(look => (look.StreakDays, look.IntroSeen, look.Unlocked) = (29, true, ["streak14"]));
        File.WriteAllText(path, left);

        var look = new LookStore(path).Current;

        Assert.Equal((29, true, "streak14"), (look.StreakDays, look.IntroSeen, Assert.Single(look.Unlocked)));
    }

    [Theory]
    [InlineData("#1A0A2E", "#2F0D45", "#4B206B", "#7C52A6", "#B00DCC", "#E845FF")]
    [InlineData("#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF", "#FFFFFF")]
    [InlineData("#FFFF00", "#00FF00", "#00FFFF", "#FFA500", "#FFFF00", "#000000")]
    [InlineData("#000000", "#000000", "#000000", "#000000", "#000000", "#000000")]
    public void TextStaysReadableOnEverySurface(string night, string shadow, string cloud, string fog, string glow, string bolt)
    {
        var look = new LookSettings { Theme = LookSettings.OwnTheme, OwnGradient = [night, shadow, cloud, fog, glow, bolt] };
        var brushes = Themes.Brushes(GradientTheme.Of(look));
        Color Of(string key) => ((SolidColorBrush)brushes[key]).Color;

        foreach (var surface in new[] { "BackgroundBrush", "PopupBrush", "RaisedBrush", "HoverBrush" })
        {
            foreach (var text in new[] { "TextBrush", "MutedBrush", "SubtleBrush", "LinkBrush" })
            {
                Assert.True(Contrast(Of(text), Of(surface)) >= 4.5, $"{text} on {surface}: {Contrast(Of(text), Of(surface)):0.0}");
            }
        }

        foreach (var fill in new[] { "PlayBrush", "PlayHoverBrush", "PlayPressedBrush" })
        {
            var stops = ((LinearGradientBrush)brushes[fill]).GradientStops;
            for (var part = 0d; part <= 1; part += 0.1)
            {
                Assert.True(Contrast(Colors.White, Themes.Mix(stops[0].Color, stops[^1].Color, part)) >= 4.5, $"Play on {fill} at {part:0.0}");
            }
        }

        foreach (var fill in new[] { "AccentBrush", "AccentHoverBrush", "AccentPressedBrush" })
        {
            Assert.True(Contrast(Colors.White, Of(fill)) >= 4.3, $"Play on {fill}: {Contrast(Colors.White, Of(fill)):0.0}");
        }
    }

    [Fact]
    public void AnUnreadableOwnGradientFallsBackToTheStorm()
    {
        Assert.Equal(GradientTheme.Storm, GradientTheme.Of(new() { Theme = LookSettings.OwnTheme, OwnGradient = ["red-ish", "", "", "", "", ""] }));
        Assert.Equal(GradientTheme.Storm, GradientTheme.Of(new() { Theme = "gone" }));
    }

    [Fact]
    public void EveryPresetReadsWellAndHasAnIdOfItsOwn()
    {
        Assert.Equal(GradientTheme.Presets.Count, GradientTheme.Presets.Select(preset => preset.Id).Concat(LookSettings.OwnThemes).Distinct().Count() - LookSettings.OwnThemes.Count);
        foreach (var preset in GradientTheme.Presets)
        {
            var colors = preset.ToHex();
            TextStaysReadableOnEverySurface(colors[0], colors[1], colors[2], colors[3], colors[4], colors[5]);
        }
    }

    [Fact]
    public void ThereAreThreeOwnThemesAndTheOldOneIsTheFirst()
    {
        List<string> old = ["#0A1420", "#10283A", "#1D4A5C", "#6A9FA8", "#A33A5E", "#FFB38A"];
        var path = Path.Combine(Directory.CreateTempSubdirectory("core-look").FullName, "look.json");
        File.WriteAllText(path, $$"""{ "Theme": "own", "OwnGradient": ["{{string.Join("\", \"", old)}}"] }""");
        var store = new LookStore(path);

        Assert.Equal(("own", "My own"), (GradientTheme.Of(store.Current).Id, GradientTheme.Of(store.Current).Name));
        Assert.Equal(old, GradientTheme.Of(store.Current).ToHex());

        store.Change(look =>
        {
            look.SetOwnColors("own2", GradientTheme.Presets[1].ToHex());
            look.SetOwnColors("own3", GradientTheme.Presets[2].ToHex());
            look.Theme = "own3";
        });
        var again = new LookStore(path).Current;

        Assert.Equal(["My own", "My own 2", "My own 3"], LookSettings.OwnThemes.Select(id => GradientTheme.Own(again, id)!.Name));
        Assert.Equal(old, GradientTheme.Own(again, "own")!.ToHex());
        Assert.Equal(GradientTheme.Presets[1].Colors, GradientTheme.Own(again, "own2")!.Colors);
        Assert.Equal(("own3", GradientTheme.Presets[2].Night), (GradientTheme.Of(again).Id, GradientTheme.Of(again).Night));
    }

    [Fact]
    public void APastedThemeTakesAFreePlaceFirst()
    {
        static List<string> Colors(int step) => [.. Enumerable.Range(1, 6).Select(part => $"#{part * step:X2}0102")];
        var look = new LookSettings { Theme = LookSettings.OwnTheme, OwnGradient = Colors(1) };
        Assert.Equal(("own2", true), (GradientTheme.OwnFor(look, out var free), free));

        look.OwnGradient2 = Colors(2);
        Assert.Equal(("own3", true), (GradientTheme.OwnFor(look, out free), free));

        look.OwnGradient3 = Colors(3);
        Assert.Equal(("own", false), (GradientTheme.OwnFor(look, out free), free));
        look.Theme = "own2";
        Assert.Equal(("own2", false), (GradientTheme.OwnFor(look, out free), free));

        // A preset's colours aren't lost.
        look.OwnGradient3 = GradientTheme.Storm.ToHex();
        Assert.Equal(("own3", true), (GradientTheme.OwnFor(look, out free), free));
    }

    [Fact]
    public void ACodeCarriesAThemeToAFriend()
    {
        var random = new Random(3);
        foreach (var theme in GradientTheme.Presets)
        {
            Assert.Equal(theme.Colors, ThemeCode.Read(ThemeCode.Write(theme)));
        }

        for (var turn = 0; turn < 200; ++turn)
        {
            Color Any() => Color.FromRgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            var theme = new GradientTheme("own", "", Any(), Any(), Any(), Any(), Any(), Any());
            var code = ThemeCode.Write(theme);
            Assert.Matches("^CORE(-[0-9A-HJKMNP-TV-Z]{8}){4}$", code);
            Assert.Equal(theme.Colors, ThemeCode.Read(code));
            // As people type and paste them.
            Assert.Equal(theme.Colors, ThemeCode.Read($"  {code.ToLowerInvariant().Replace("-", " ").Replace('0', 'o')}\n"));
        }
    }

    [Fact]
    public void ADamagedCodeIsRefused()
    {
        var code = ThemeCode.Write(GradientTheme.Storm);
        Assert.Null(ThemeCode.Read(null));
        Assert.Null(ThemeCode.Read("CORE-"));
        Assert.Null(ThemeCode.Read(code[..^1]));
        Assert.Null(ThemeCode.Read(code + "0"));
        for (var at = 5; at < code.Length; ++at)
        {
            if (code[at] != '-')
            {
                Assert.Null(ThemeCode.Read(code[..at] + (code[at] == '7' ? '8' : '7') + code[(at + 1)..]));
            }
        }
    }

    [Theory]
    [InlineData("#E845FF")]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#FF0000")]
    [InlineData("#1A0A2E")]
    [InlineData("#00FFFE")]
    public void APickedColourIsTheOneShown(string hex) => Assert.Equal(hex, GradientTheme.Hex(Hsv.Of(GradientTheme.TryRgb(hex)!.Value).ToColor()));

    private static double Contrast(Color one, Color other)
    {
        double a = Themes.Luminance(one), b = Themes.Luminance(other);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }
}
