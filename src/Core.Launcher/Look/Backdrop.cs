using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>What fills the window behind the pages. For now the theme's storm alone; pictures, fades and the overlay go in here.</summary>
public sealed class Backdrop : IBackdrop
{
    private readonly LookStore _look;
    private readonly Image _storm = new() { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private GradientTheme? _shown;

    public Backdrop(LookStore look, AppActivity activity)
    {
        _look = look;
        RenderOptions.SetBitmapScalingMode(_storm, BitmapScalingMode.HighQuality);
        View = new Grid { Children = { _storm }, IsHitTestVisible = false, ClipToBounds = true };
        look.Changed += Follow;
        Follow();
    }

    public FrameworkElement View { get; }

    public void Next()
    {
    }

    private void Follow()
    {
        var theme = GradientTheme.Of(_look.Current);
        if (theme != _shown)
        {
            _shown = theme;
            Themes.Apply(theme);
            _storm.Source = StormPainter.Paint(theme);
        }
    }
}
