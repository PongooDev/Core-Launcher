using System.Windows.Media;

namespace Core.Launcher;

/// <summary>A colour as hue (0 to 360), saturation and brightness (0 to 1), the way it is picked.</summary>
public readonly record struct Hsv(double Hue, double Saturation, double Value)
{
    public static Hsv Of(Color color)
    {
        double r = color.R / 255d, g = color.G / 255d, b = color.B / 255d;
        double most = Math.Max(r, Math.Max(g, b)), span = most - Math.Min(r, Math.Min(g, b));
        var hue = span == 0 ? 0
            : most == r ? (g - b) / span + 6
            : most == g ? (b - r) / span + 2
            : (r - g) / span + 4;
        return new(hue % 6 * 60, most == 0 ? 0 : span / most, most);
    }

    public Color ToColor()
    {
        var (hue, saturation, value) = (Hue, Saturation, Value);
        byte Part(double offset)
        {
            var k = (offset + hue / 60) % 6;
            return (byte)Math.Round((value - value * saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1)) * 255);
        }

        return Color.FromRgb(Part(5), Part(3), Part(1));
    }
}
