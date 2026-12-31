using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Core.Launcher;

/// <summary>What Corey says: words, sometimes a button, in his own outline, with a point towards him.</summary>
public sealed class CoreyBubble : Grid
{
    private const double Tip = 10;

    private readonly TextBlock _words = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 230, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _button = new() { Padding = new Thickness(11, 4, 11, 5), Margin = new Thickness(0, 7, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _no = new() { Padding = new Thickness(9, 4, 9, 5), Margin = new Thickness(6, 7, 0, 0) };
    private readonly Path _point;
    private Action? _action;

    public CoreyBubble()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(Tip) });
        var frame = new PixelFrame { Cell = 2, Child = new StackPanel { Margin = new Thickness(8, 5, 8, 7), Children = { _words, new StackPanel { Orientation = Orientation.Horizontal, Children = { _button, _no } } } } };
        frame.SetResourceReference(PixelFrame.FillProperty, "PopupBrush");
        SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
        Children.Add(frame);
        // Steps like the outline's: the blue shows round the black, the fill opens into the bubble.
        _point = new Path { Data = Geometry.Parse("M0,0H16V2H14V4H12V6H10V8H6V6H4V4H2V2H0Z"), Fill = frame.Ring, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, -2, 0, 0) };
        SetRow(_point, 1);
        Children.Add(_point);
        _button.Click += (_, _) => Press();
        _no.SetResourceReference(StyleProperty, "GhostButton");
        _no.Click += (_, _) => Hide();
        Background = Brushes.Transparent;
        Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(_words, AutomationLiveSetting.Polite);
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(this, true);
    }

    public bool Showing => Visibility == Visibility.Visible;

    public string Text => _words.Text;

    /// <summary>There is a button to say no with, so the choice is the player's.</summary>
    public bool Asks => Showing && _no.Visibility == Visibility.Visible;

    /// <summary>Asks "Need help?" and is a button as a whole, so it's easy to hit. With <paramref name="no"/> only its buttons are.</summary>
    public void Show(string text, string? button, Action? action, string? no = null)
    {
        _no.Content = no;
        _no.Visibility = no is null ? Visibility.Collapsed : Visibility.Visible;
        _words.Text = text;
        _action = action;
        _button.Content = button;
        _button.Visibility = button is null ? Visibility.Collapsed : Visibility.Visible;
        Cursor = action is null || no is not null ? null : System.Windows.Input.Cursors.Hand;
        Visibility = Visibility.Visible;
        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
    }

    public void Hide()
    {
        Visibility = Visibility.Collapsed;
        _action = null;
    }

    /// <summary>
    /// The first place round him, above him first, that covers none of <paramref name="taken"/>; if there is none, above him
    /// as far as the stage reaches.
    /// </summary>
    public static Rect Place(Size size, Rect body, double head, Size stage, IReadOnlyList<Rect> taken)
    {
        var top = body.Top - head - size.Height;
        var middle = body.Left + body.Width / 2 - size.Width / 2;
        var beside = body.Top - size.Height / 2;
        Point[] places =
        [
            new(middle, top), new(body.Left + 8, top), new(body.Right - 8 - size.Width, top),
            new(body.Right + 12, beside), new(body.Left - 12 - size.Width, beside),
        ];
        var kept = places.Select(place => new Rect(new Point(Math.Clamp(place.X, 6, Math.Max(6, stage.Width - size.Width - 6)), Math.Clamp(place.Y, 6, Math.Max(6, stage.Height - size.Height))), size))
            .Where(box => !box.IntersectsWith(body)).ToArray();
        return kept.FirstOrDefault(box => !taken.Any(box.IntersectsWith), kept.FirstOrDefault(new Rect(new Point(middle, Math.Max(6, top)), size)));
    }

    public void PlaceAt(Rect box, Rect body)
    {
        Canvas.SetLeft(this, Math.Round(box.Left));
        Canvas.SetTop(this, Math.Round(box.Top));
        var above = box.Bottom <= body.Top + 1;
        _point.Visibility = above ? Visibility.Visible : Visibility.Hidden;
        _point.Margin = new Thickness(Math.Clamp(Math.Round(body.Left + body.Width / 2 - 8 - box.Left), 8, Math.Max(8, box.Width - 26)), -2, 0, 0);
    }

    protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (Asks)
        {
            // A click beside the buttons is neither yes nor no.
        }
        else if (_action is not null && !e.Handled)
        {
            Press();
        }
        else
        {
            Hide();
        }

        e.Handled = true;
    }

    private void Press()
    {
        var action = _action;
        Hide();
        action?.Invoke();
    }
}
