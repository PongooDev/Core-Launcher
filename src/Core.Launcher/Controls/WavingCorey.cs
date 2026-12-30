using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>Corey as he is on the sheet, three times his size: he waves once when he is shown, then stands still. For setup, which has no Corey stage.</summary>
public sealed class WavingCorey : Grid
{
    private const int Scale = 3;

    private readonly Image _corey = new() { Stretch = Stretch.Fill };

    public WavingCorey()
    {
        IsHitTestVisible = false;
        using var stream = Application.GetResourceStream(new Uri("/CoreLauncher;component/Assets/Corey/corey.json", UriKind.Relative)).Stream;
        using var book = JsonDocument.Parse(stream);
        var sheet = book.RootElement;
        var cell = sheet.GetProperty("cell").GetInt32();
        var columns = sheet.GetProperty("columns").GetInt32();
        var picture = Load("corey.png");
        BitmapSource Cell(int number) => new CroppedBitmap(picture, new Int32Rect(number % columns * cell, number / columns * cell, cell, cell));

        (Width, Height) = (cell * Scale, cell * Scale);
        var glowSize = sheet.GetProperty("glowSize").GetDouble() * Scale;
        var center = sheet.GetProperty("glowCenter");
        Children.Add(new Image
        {
            Source = Load("glow.png"), Width = glowSize, Height = glowSize, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(center[0].GetDouble() * Scale - glowSize / 2, center[1].GetDouble() * Scale - glowSize / 2, -glowSize, -glowSize),
        });
        RenderOptions.SetBitmapScalingMode(_corey, BitmapScalingMode.NearestNeighbor);
        _corey.Source = Cell(0);
        Children.Add(_corey);
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var wave = new ObjectAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop, BeginTime = TimeSpan.FromMilliseconds(600) };
        var time = TimeSpan.Zero;
        foreach (var frame in sheet.GetProperty("anims").GetProperty("wave").GetProperty("frames").EnumerateArray())
        {
            wave.KeyFrames.Add(new DiscreteObjectKeyFrame(Cell(frame.GetProperty("c").GetInt32()), time));
            time += TimeSpan.FromMilliseconds(frame.GetProperty("ms").GetInt32());
        }

        wave.Duration = time;
        Loaded += (_, _) => _corey.BeginAnimation(Image.SourceProperty, wave);
    }

    private static BitmapImage Load(string name) => new(new Uri($"pack://application:,,,/CoreLauncher;component/Assets/Corey/{name}"));
}
