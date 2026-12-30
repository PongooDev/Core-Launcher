using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>
/// Paints a theme's storm: clouds from layered noise, dark at the edges, with a few glowing patches where lightning is
/// inside. Small on purpose; stretched over the window it stays soft. The same seed always gives the same sky.
/// </summary>
public static class StormPainter
{
    public static BitmapSource Paint(GradientTheme theme, int width = 480, int height = 270, uint seed = 11)
    {
        var pixels = new byte[width * height * 4];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; ++x)
            {
                double u = (double)x / width, v = (double)y / height;
                // Noise that bends the next noise gives the torn, rolling shapes a plain gradient doesn't have.
                double bendX = Cloud(u * 3.1, v * 2.3, 3, seed), bendY = Cloud(u * 3.1 + 7, v * 2.3 + 3, 3, seed + 5);
                var body = Cloud(u * 3.4 + bendX * 1.9, v * 3.6 + bendY * 1.5, 5, seed + 9);
                var wisps = Cloud(u * 9 + bendY * 3, v * 13 + bendX * 2, 3, seed + 21);
                double dx = u - 0.56, dy = v - 0.4;
                var edge = Math.Clamp(1.12 - (dx * dx * 1.7 + dy * dy * 2.6), 0, 1);
                var light = Math.Clamp((body - 0.3) * 1.75 * edge + (wisps - 0.5) * 0.16, 0, 1);

                var color = light < 0.33 ? Blend(theme.Night, theme.Shadow, light / 0.33)
                    : light < 0.66 ? Blend(theme.Shadow, theme.Cloud, (light - 0.33) / 0.33)
                    : Blend(theme.Cloud, theme.Fog, (light - 0.66) / 0.34 * 0.85);

                // Lightning inside the cloud: rare, small, and only where it is already bright.
                var strike = Math.Clamp((Cloud(u * 2.6 + 11, v * 3.1 + bendX, 2, seed + 33) - 0.66) * 4.2, 0, 1) * Math.Clamp(light * 1.6 - 0.35, 0, 1);
                color = Blend(color, theme.Glow, strike * 0.55);
                color = Blend(color, theme.Bolt, Math.Clamp(strike - 0.6, 0, 1) * 0.6);

                // Half a step of grain, or the dark parts show bands.
                var grain = (Hash(x, y, seed) - 0.5) * 2.2;
                var at = (y * width + x) * 4;
                pixels[at] = Byte(color.B + grain);
                pixels[at + 1] = Byte(color.G + grain);
                pixels[at + 2] = Byte(color.R + grain);
                pixels[at + 3] = 255;
            }
        });
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static (double R, double G, double B) Blend(Color from, Color to, double part) => Blend((from.R, from.G, from.B), to, part);

    private static (double R, double G, double B) Blend((double R, double G, double B) from, Color to, double part) =>
        (from.R + (to.R - from.R) * part, from.G + (to.G - from.G) * part, from.B + (to.B - from.B) * part);

    private static byte Byte(double value) => (byte)Math.Clamp(value, 0, 255);

    private static double Cloud(double x, double y, int layers, uint seed)
    {
        double sum = 0, weight = 0.5, total = 0;
        for (var layer = 0; layer < layers; ++layer)
        {
            sum += Smooth(x, y, seed + (uint)layer) * weight;
            total += weight;
            weight *= 0.5;
            x *= 2.03;
            y *= 2.03;
        }

        return sum / total;
    }

    private static double Smooth(double x, double y, uint seed)
    {
        int cellX = (int)Math.Floor(x), cellY = (int)Math.Floor(y);
        double u = x - cellX, v = y - cellY;
        u = u * u * (3 - 2 * u);
        v = v * v * (3 - 2 * v);
        var top = Hash(cellX, cellY, seed) * (1 - u) + Hash(cellX + 1, cellY, seed) * u;
        var bottom = Hash(cellX, cellY + 1, seed) * (1 - u) + Hash(cellX + 1, cellY + 1, seed) * u;
        return top * (1 - v) + bottom * v;
    }

    private static double Hash(int x, int y, uint seed)
    {
        var value = unchecked((uint)x * 374761393u + (uint)y * 668265263u + seed * 2246822519u);
        value = unchecked((value ^ (value >> 13)) * 1274126177u);
        return (value ^ (value >> 16)) / (double)uint.MaxValue;
    }
}
