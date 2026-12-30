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

    private static double Contrast(Color one, Color other)
    {
        double a = Themes.Luminance(one), b = Themes.Luminance(other);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }
}
