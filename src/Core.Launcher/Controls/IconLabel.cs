using System.Windows;
using System.Windows.Controls;

namespace Core.Launcher;

/// <summary>An icon and a word, for a button.</summary>
public sealed class IconLabel : StackPanel
{
    private readonly PixelIcon _icon = new() { Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center };

    public IconLabel()
    {
        Orientation = Orientation.Horizontal;
        Children.Add(_icon);
        Children.Add(_text);
    }

    public string Kind
    {
        get => _icon.Kind;
        set => _icon.Kind = value;
    }

    public string Text
    {
        get => _text.Text;
        set => _text.Text = value;
    }
}
