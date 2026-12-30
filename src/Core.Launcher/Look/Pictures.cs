using System.Collections;
using System.IO;
using System.Resources;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>The background pictures inside the exe: every background* in Assets/Fortnite, so a new file joins in by itself.</summary>
public static class Pictures
{
    private const string Folder = "assets/fortnite/";

    /// <summary>What the pictures and the overlay are at their widest.</summary>
    private const int FullWidth = 1600;

    public static IReadOnlyList<string> Names { get; } = Find();

    /// <summary>Decoded no wider than needed and frozen, so it can be made off the UI thread. Null when it can't be read.</summary>
    public static BitmapSource? Load(string name, double width)
    {
        try
        {
            using var stream = Application.GetResourceStream(new Uri($"/CoreLauncher;component/{Folder}{name}", UriKind.Relative)).Stream;
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = stream;
            if (width > 0 && width < FullWidth)
            {
                picture.DecodePixelWidth = (int)width;
            }

            picture.EndInit();
            picture.Freeze();
            return picture;
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>The picture's shape, its alpha, all in one colour.</summary>
    public static BitmapSource Painted(BitmapSource shape, Color color)
    {
        var pixels = new FormatConvertedBitmap(shape, PixelFormats.Bgra32, null, 0);
        var (width, height) = (pixels.PixelWidth, pixels.PixelHeight);
        var data = new byte[width * height * 4];
        pixels.CopyPixels(data, width * 4, 0);
        for (var at = 0; at < data.Length; at += 4)
        {
            (data[at], data[at + 1], data[at + 2]) = (color.B, color.G, color.R);
        }

        var painted = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, data, width * 4);
        painted.Freeze();
        return painted;
    }

    private static string[] Find()
    {
        var assembly = typeof(Pictures).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetName().Name + ".g.resources");
        if (stream is null)
        {
            return [];
        }

        using var reader = new ResourceReader(stream);
        var names = new List<string>();
        for (var entry = ((IEnumerable)reader).GetEnumerator() as IDictionaryEnumerator; entry!.MoveNext();)
        {
            // The key alone: asking for the value would read the picture.
            if (entry.Key is string key && key.StartsWith(Folder + "background", StringComparison.OrdinalIgnoreCase))
            {
                names.Add(key[Folder.Length..]);
            }
        }

        return [.. names.Order()];
    }
}
