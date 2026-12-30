using System.Collections;
using System.IO;
using System.Resources;
using System.Windows;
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
