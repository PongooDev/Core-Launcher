using System.Windows;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>
/// Turns a <see cref="GradientTheme"/> into the brushes Theme.xaml's styles use. They are always used as
/// DynamicResource, so a new theme counts at once. Colours that would make text unreadable are pulled back first:
/// every text brush keeps at least 4.5:1 on every surface, whatever the player picks.
/// </summary>
public static class Themes
{
    public static void Apply(GradientTheme theme)
    {
        // Another thread's application is only there in tests; touching its resources from here would block both.
        if (Application.Current is { } app && app.CheckAccess())
        {
            Apply(theme, app.Resources);
        }
    }

    public static void Apply(GradientTheme theme, ResourceDictionary resources)
    {
        foreach (var (key, brush) in Brushes(theme))
        {
            resources[key] = brush;
        }
    }

    internal static Dictionary<string, Brush> Brushes(GradientTheme theme)
    {
        var night = AtMost(theme.Night, 0.012);
        var shadow = AtMost(theme.Shadow, 0.022);
        var cloud = AtMost(theme.Cloud, 0.045);
        var fog = AtMost(theme.Fog, 0.16);
        var glow = AtMost(theme.Glow, 0.17);
        var bolt = AtLeast(theme.Bolt, 0.24);

        var hover = Mix(cloud, fog, 0.22);
        // The lightest surface text stands on decides how light the dim texts have to be.
        var text = Mix(Colors.White, fog, 0.06);
        var muted = ReadableOn(hover, Mix(Colors.White, fog, 0.42));
        var subtle = ReadableOn(hover, ReadableOn(night, Mix(Colors.White, fog, 0.6)));

        var side = new LinearGradientBrush(Alpha(Mix(night, Colors.Black, 0.25), 0.88), Alpha(night, 0.62), 0);
        side.Freeze();
        var brushes = new Dictionary<string, Brush>
        {
            ["BackgroundBrush"] = Solid(night),
            ["SidebarBrush"] = side,
            ["PanelBrush"] = Solid(Alpha(Mix(night, shadow, 0.55), 0.86)),
            // Lists, tooltips and dialogs lie over text, so they let nothing through.
            ["PopupBrush"] = Solid(Mix(night, shadow, 0.9)),
            ["InsetBrush"] = Solid(Alpha(Mix(night, Colors.Black, 0.35), 0.72)),
            ["RaisedBrush"] = Solid(Mix(shadow, cloud, 0.62)),
            ["HoverBrush"] = Solid(hover),
            ["VeilBrush"] = Solid(Alpha(Mix(fog, Colors.White, 0.35), 0.17)),
            ["VeilHoverBrush"] = Solid(Alpha(Mix(fog, Colors.White, 0.35), 0.09)),
            ["BorderBrush"] = Solid(Alpha(Mix(fog, Colors.White, 0.12), 0.38)),
            ["TextBrush"] = Solid(text),
            ["MutedBrush"] = Solid(muted),
            ["SubtleBrush"] = Solid(subtle),
            ["AccentBrush"] = Solid(glow),
            ["AccentHoverBrush"] = Solid(AtMost(Mix(glow, bolt, 0.35), 0.19)),
            ["PlayBrush"] = Play(PlayFrom(theme), PlayTo(theme)),
            ["PlayHoverBrush"] = Play(AtMost(AtLeast(PlayFrom(theme), 0.172), White45), AtMost(AtLeast(PlayTo(theme), 0.172), White45)),
            ["PlayPressedBrush"] = Play(Mix(PlayFrom(theme), night, 0.22), Mix(PlayTo(theme), night, 0.22)),
            ["AccentPressedBrush"] = Solid(Mix(glow, night, 0.3)),
            ["AccentSoftBrush"] = Solid(Alpha(glow, 0.3)),
            ["BoltBrush"] = Solid(bolt),
            ["LinkBrush"] = Solid(Mix(bolt, Colors.White, 0.45)),
        };
        return brushes;
    }

    /// <summary>The lightest a colour may be under white text at 4.5:1.</summary>
    private const double White45 = 0.1833;

    // Play: the storm across the button, from the lit corner to the fog. The Storm theme's are about #B81FD6 and #7C52A6.
    private static Color PlayFrom(GradientTheme theme) => AtMost(Mix(theme.Glow, theme.Bolt, 0.17), 0.175);

    private static Color PlayTo(GradientTheme theme) => AtMost(theme.Fog, 0.16);

    private static LinearGradientBrush Play(Color from, Color to)
    {
        var brush = new LinearGradientBrush(from, to, new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        return brush;
    }

    internal static Color Mix(Color from, Color to, double part) => Color.FromRgb(
        (byte)Math.Round(from.R + (to.R - from.R) * part),
        (byte)Math.Round(from.G + (to.G - from.G) * part),
        (byte)Math.Round(from.B + (to.B - from.B) * part));

    private static Color Alpha(Color color, double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>WCAG's relative luminance.</summary>
    internal static double Luminance(Color color)
    {
        static double Linear(byte value) => value / 255d is var part && part <= 0.03928 ? part / 12.92 : Math.Pow((value / 255d + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }

    /// <summary>The colour, made lighter until it has 4.6:1 on a dark surface.</summary>
    private static Color ReadableOn(Color surface, Color color)
    {
        var needed = (Luminance(surface) + 0.05) * 4.6 - 0.05;
        for (var step = 0; step < 60 && Luminance(color) < needed; ++step)
        {
            color = Mix(color, Colors.White, 0.06);
        }

        return color;
    }

    private static Color AtMost(Color color, double luminance)
    {
        for (var step = 0; step < 60 && Luminance(color) > luminance; ++step)
        {
            color = Mix(color, Colors.Black, 0.06);
        }

        return color;
    }

    private static Color AtLeast(Color color, double luminance)
    {
        for (var step = 0; step < 60 && Luminance(color) < luminance; ++step)
        {
            color = Mix(color, Colors.White, 0.06);
        }

        return color;
    }
}
