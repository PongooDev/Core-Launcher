using System.Windows.Media;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// Six colours: four for the storm, darkest to lightest, and two accents (the one buttons are filled with, and its bright
/// one for marks). Everything the theme paints is mixed from them (<see cref="Themes"/>).
/// </summary>
public sealed record GradientTheme(string Id, string Name, Color Night, Color Shadow, Color Cloud, Color Fog, Color Glow, Color Bolt)
{
    /// <summary>The default: Save the World's storm, in the owner's colours.</summary>
    public static GradientTheme Storm { get; } = new(LookSettings.DefaultTheme, "Storm",
        Rgb("#1A0A2E"), Rgb("#2F0D45"), Rgb("#4B206B"), Rgb("#7C52A6"), Rgb("#B00DCC"), Rgb("#E845FF"));

    public static IReadOnlyList<GradientTheme> Presets { get; } = [Storm];

    /// <summary>The theme the settings name; the storm when they name nothing usable.</summary>
    public static GradientTheme Of(LookSettings look)
    {
        if (look.Theme == LookSettings.OwnTheme && look.OwnGradient is { Count: 6 } own)
        {
            try
            {
                return new(LookSettings.OwnTheme, "My own", Rgb(own[0]), Rgb(own[1]), Rgb(own[2]), Rgb(own[3]), Rgb(own[4]), Rgb(own[5]));
            }
            catch (Exception exception) when (exception is FormatException or NotSupportedException)
            {
                return Storm;
            }
        }

        return Presets.FirstOrDefault(preset => preset.Id == look.Theme) ?? Storm;
    }

    public static Color Rgb(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
