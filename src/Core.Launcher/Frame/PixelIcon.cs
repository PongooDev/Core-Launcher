using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>
/// A 16 x 16 pixel icon by name: the geometry <c>Icon.&lt;Kind&gt;</c> from Assets/Corey/icons.xaml, in the text colour
/// around it. Sizes are 16 or 32. A name without a drawing shows Windows' own sign for it.
/// </summary>
public sealed class PixelIcon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(PixelIcon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(PixelIcon),
        new FrameworkPropertyMetadata(SystemColors.ControlTextBrush, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(nameof(Size), typeof(double), typeof(PixelIcon),
        new FrameworkPropertyMetadata(16d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Typeface Signs = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static readonly Dictionary<string, char> Fallback = new()
    {
        ["Home"] = '\uE80F', ["Servers"] = '\uE968', ["Islands"] = '\uE909', ["Profile"] = '\uE8AB', ["Logs"] = '\uE9F9', ["Corey"] = '\uE99A', ["Admin"] = '\uE7EF',
        ["Settings"] = '\uE713', ["Discord"] = '\uE8BD', ["GitHub"] = '\uE943', ["Account"] = '\uE77B', ["Play"] = '\uE768', ["Close"] = '\uE711', ["Plus"] = '\uE710',
        ["Minus"] = '\uE738', ["Friend"] = '\uE8FA', ["Player"] = '\uE77B', ["Players"] = '\uE716', ["Folder"] = '\uE838', ["Copy"] = '\uE8C8', ["Restart"] = '\uE72C',
        ["Download"] = '\uE896', ["Upload"] = '\uE898', ["Lock"] = '\uE72E', ["Unlock"] = '\uE785', ["Link"] = '\uE8A7', ["Check"] = '\uE73E', ["Search"] = '\uE721',
        ["Warning"] = '\uE7BA', ["Info"] = '\uE946', ["Trash"] = '\uE74D', ["Stop"] = '\uE71A', ["Music"] = '\uE8D6', ["MusicOff"] = '\uE74F', ["Send"] = '\uE724',
        ["ChevronDown"] = '\uE70D', ["ChevronRight"] = '\uE76C', ["ChevronUp"] = '\uE70E', ["Back"] = '\uE72B', ["Next"] = '\uE72A', ["Minimize"] = '\uE921',
        ["Maximize"] = '\uE922', ["RestoreDown"] = '\uE923', ["Star"] = '\uE734', ["Flame"] = '\uECAD', ["Shirt"] = '\uE8EC', ["Picture"] = '\uE8B9', ["Palette"] = '\uE790',
        ["Gift"] = '\uE8E1', ["Zip"] = '\uE8B7', ["Stats"] = '\uE9D2', ["Bug"] = '\uEBE8',
    };

    static PixelIcon()
    {
        VerticalAlignmentProperty.OverrideMetadata(typeof(PixelIcon), new FrameworkPropertyMetadata(VerticalAlignment.Center));
        IsHitTestVisibleProperty.OverrideMetadata(typeof(PixelIcon), new UIPropertyMetadata(false));
    }

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override void OnRender(DrawingContext drawing)
    {
        if (TryFindResource("Icon." + Kind) is Geometry pixels)
        {
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            drawing.PushTransform(new ScaleTransform(Size / 16, Size / 16));
            drawing.DrawGeometry(Foreground, null, pixels);
            drawing.Pop();
        }
        else if (Fallback.TryGetValue(Kind, out var sign))
        {
            var text = new FormattedText(sign.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Signs, Size * 0.94, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(text, new Point((Size - text.Width) / 2, (Size - text.Height) / 2));
        }
    }
}
