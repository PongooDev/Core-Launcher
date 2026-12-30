using System.Globalization;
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

    public static IReadOnlyList<GradientTheme> Presets { get; } =
    [
        Storm,
        Of("slurp", "Slurp", "#04172B", "#07294A", "#0B4A72", "#3A8FB0", "#0077C8", "#4FE3FF"),
        Of("lava", "Lava", "#1C0A08", "#34100B", "#5E1F12", "#A85A34", "#C93A12", "#FF9A3D"),
        Of("cherry", "Cherry", "#1F0716", "#3A0B27", "#66183F", "#B0567E", "#CF1B5E", "#FF7DAA"),
        Of("jungle", "Jungle", "#0A1812", "#10291E", "#1C4A34", "#5B8F68", "#8A6A00", "#FFD23F"),
        Of("dusk", "Dusk", "#121130", "#231D4F", "#523566", "#C0778A", "#C4461F", "#FFB067"),
        Of("ice", "Ice", "#0D1726", "#182840", "#2F4B6B", "#8FAFC9", "#2F6FC4", "#BFE8FF"),
        Of("night", "Night", "#0C0D11", "#16181F", "#282C37", "#6B7180", "#4A5470", "#D5DCEB"),
    ];

    /// <summary>In the order they are saved, shown and shared: darkest to lightest, then the two accents.</summary>
    public IReadOnlyList<Color> Colors => [Night, Shadow, Cloud, Fog, Glow, Bolt];

    /// <summary>For the fine lines over the background: the fog, lit up. The Storm's is about #CF9EFF.</summary>
    public Color Lines
    {
        get
        {
            var top = Math.Max((byte)1, Math.Max(Fog.R, Math.Max(Fog.G, Fog.B)));
            byte Lit(byte part) => (byte)(part * 255 / top);
            return Themes.Mix(Color.FromRgb(Lit(Fog.R), Lit(Fog.G), Lit(Fog.B)), System.Windows.Media.Colors.White, 0.25);
        }
    }

    public List<string> ToHex() => [.. Colors.Select(Hex)];

    /// <summary>The theme the settings name; the storm when they name nothing usable.</summary>
    public static GradientTheme Of(LookSettings look) =>
        (LookSettings.OwnThemes.Contains(look.Theme) ? Own(look, look.Theme) : Presets.FirstOrDefault(preset => preset.Id == look.Theme)) ?? Storm;

    /// <summary>One of the player's own, used or not; null when it is empty or can't be read.</summary>
    public static GradientTheme? Own(LookSettings look, string id) =>
        look.OwnColors(id) is { Count: 6 } own && own.Select(TryRgb).OfType<Color>().ToArray() is { Length: 6 } colors
            ? new(id, OwnName(id), colors[0], colors[1], colors[2], colors[3], colors[4], colors[5])
            : null;

    public static string OwnName(string id) => id == LookSettings.OwnTheme ? "My own" : $"My own {id[LookSettings.OwnTheme.Length..]}";

    /// <summary>
    /// Where a pasted theme goes: the own theme in use if it is free, else the first free one, else the one in use (or the
    /// first). Free: empty, or with a preset's colours, which aren't lost.
    /// </summary>
    public static string OwnFor(LookSettings look, out bool free)
    {
        bool Free(string id) => Own(look, id) is not { } own || Presets.Any(preset => preset.Colors.SequenceEqual(own.Colors));
        var inUse = LookSettings.OwnThemes.Contains(look.Theme) ? look.Theme : LookSettings.OwnTheme;
        var place = LookSettings.OwnThemes.OrderByDescending(id => id == inUse).FirstOrDefault(Free);
        free = place is not null;
        return place ?? inUse;
    }

    private static GradientTheme Of(string id, string name, params string[] colors) =>
        new(id, name, Rgb(colors[0]), Rgb(colors[1]), Rgb(colors[2]), Rgb(colors[3]), Rgb(colors[4]), Rgb(colors[5]));

    public static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>#RRGGBB, with or without the #; null when it is anything else.</summary>
    public static Color? TryRgb(string? hex)
    {
        var digits = (hex ?? "").Trim().TrimStart('#');
        return digits.Length == 6 && digits.All(char.IsAsciiHexDigit) && uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)
            ? Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
            : null;
    }

    private static Color Rgb(string hex) => TryRgb(hex) ?? throw new FormatException(hex);
}
