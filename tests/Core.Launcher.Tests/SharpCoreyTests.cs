using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher.Tests;

public sealed class SharpCoreyTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void EveryPixelOfHimIsOneOfTheSheetsColours(double scale)
    {
        Exception? failure = null;
        var ui = new Thread(() => failure = Record.Exception(() => Look(scale)));
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        Assert.Null(failure);
    }

    private static void Look(double scale)
    {
        var sheet = CoreySheet.Shared;
        var stage = new Canvas { Width = 400, Height = 300 };
        VisualTreeHelper.SetRootDpi(stage, new DpiScale(scale, scale));
        // Dressed and big, plain and small, both at a place between two pixels.
        SpriteView him = new(glow: false), small = new(2, glow: false);
        him.Wear(sheet.Looks.Values.First().Pieces, 0);
        foreach (var (view, at) in new[] { (him, new Point(120.3, 200.7)), (small, new Point(290.6, 180.2)) })
        {
            stage.Children.Add(view);
            view.Play("idle", 0);
            view.MoveTo(at);
        }

        stage.Measure(new Size(400, 300));
        stage.Arrange(new Rect(0, 0, 400, 300));
        stage.UpdateLayout();
        var (wide, high) = ((int)(400 * scale), (int)(300 * scale));
        var picture = new RenderTargetBitmap(wide, high, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(stage);
        var drawn = new int[wide * high];
        picture.CopyPixels(drawn, wide * 4, 0);

        var cell = new int[sheet.Cell * sheet.Cell];
        sheet.Compose(cell, "idle", 0, him.Pieces, 0);
        var colours = cell.ToHashSet();
        sheet.Compose(cell, "idle", 0, [], 0);
        colours.UnionWith(cell);
        colours.Add(0);
        Assert.True(drawn.Distinct().Count() > 4);
        Assert.Empty(drawn.Where(pixel => !colours.Contains(pixel)).Distinct().Select(pixel => pixel.ToString("X8")));
    }
}
