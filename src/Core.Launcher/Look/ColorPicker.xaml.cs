using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>Picks one colour: a field, a hue bar and its #RRGGBB. <see cref="Picked"/> comes when the mouse is let go, not for every step.</summary>
public partial class ColorPicker : UserControl
{
    private Hsv _color;
    private bool _showing;
    private bool _dirty;

    public ColorPicker()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Place();
    }

    public Color Color => _color.ToColor();

    public event Action<Color>? Picked;

    /// <summary>The colour while it is being dragged.</summary>
    public event Action<Color>? Moving;

    public void Show(Color color)
    {
        // Grey has no hue of its own: keep the bar where it was.
        var next = Hsv.Of(color);
        _color = next.Saturation == 0 ? next with { Hue = _color.Hue } : next;
        _dirty = false;
        Place(writeHex: true);
    }

    private void Set(Hsv color, bool writeHex = true)
    {
        _color = color;
        _dirty = true;
        Place(writeHex);
        Moving?.Invoke(Color);
    }

    private void Done()
    {
        if (_dirty)
        {
            _dirty = false;
            Picked?.Invoke(Color);
        }
    }

    private void Place(bool writeHex = false)
    {
        Field.Background = new SolidColorBrush(new Hsv(_color.Hue, 1, 1).ToColor());
        Canvas.SetLeft(Mark, _color.Saturation * Field.ActualWidth - 6);
        Canvas.SetTop(Mark, (1 - _color.Value) * Field.ActualHeight - 6);
        Canvas.SetLeft(HueMark, _color.Hue / 360 * Hues.ActualWidth - 3);
        if (writeHex)
        {
            _showing = true;
            Hex.Text = GradientTheme.Hex(Color);
            _showing = false;
        }
    }

    private void OnFieldDown(object sender, MouseButtonEventArgs e)
    {
        Field.Focus();
        Field.CaptureMouse();
        OnFieldMove(sender, e);
        e.Handled = true;
    }

    private void OnFieldMove(object sender, MouseEventArgs e)
    {
        if (Field.IsMouseCaptured)
        {
            var at = e.GetPosition(Field);
            Set(_color with { Saturation = Math.Clamp(at.X / Field.ActualWidth, 0, 1), Value = 1 - Math.Clamp(at.Y / Field.ActualHeight, 0, 1) });
        }
    }

    private void OnHueDown(object sender, MouseButtonEventArgs e)
    {
        Hues.Focus();
        Hues.CaptureMouse();
        OnHueMove(sender, e);
        e.Handled = true;
    }

    private void OnHueMove(object sender, MouseEventArgs e)
    {
        if (Hues.IsMouseCaptured)
        {
            Set(_color with { Hue = Math.Clamp(e.GetPosition(Hues).X / Hues.ActualWidth, 0, 1) * 359.9 });
        }
    }

    private void OnUp(object sender, MouseButtonEventArgs e) => ((UIElement)sender).ReleaseMouseCapture();

    private void OnReleased(object sender, MouseEventArgs e) => Done();

    private void OnFieldKey(object sender, KeyEventArgs e)
    {
        var (across, up) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, 1), Key.Down => (0, -1), _ => (0, 0) };
        if ((across, up) != (0, 0))
        {
            Set(_color with { Saturation = Math.Clamp(_color.Saturation + across * 0.03, 0, 1), Value = Math.Clamp(_color.Value + up * 0.03, 0, 1) });
            Done();
            e.Handled = true;
        }
    }

    private void OnHueKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right)
        {
            Set(_color with { Hue = Math.Clamp(_color.Hue + (e.Key == Key.Left ? -5 : 5), 0, 359.9) });
            Done();
            e.Handled = true;
        }
    }

    private void OnHex(object sender, TextChangedEventArgs e)
    {
        if (!_showing && GradientTheme.TryRgb(Hex.Text) is { } color)
        {
            Set(Hsv.Of(color), writeHex: false);
        }
    }

    private void OnHexDone(object sender, RoutedEventArgs e)
    {
        Done();
        Place(writeHex: true);
    }

    private void OnHexKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnHexDone(sender, e);
            e.Handled = true;
        }
    }
}
