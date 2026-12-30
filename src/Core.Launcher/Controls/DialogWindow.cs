using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace Core.Launcher;

/// <summary>
/// The launcher's own dialog, for every question and message: <c>Title</c> is the question, <see cref="Sign"/> its icon,
/// <see cref="Footer"/> its buttons. The window behind it goes dark while it is open.
/// </summary>
public class DialogWindow : Window
{
    public static readonly DependencyProperty SignProperty = DependencyProperty.Register(nameof(Sign), typeof(string), typeof(DialogWindow), new PropertyMetadata("Info"));

    public static readonly DependencyProperty SignBrushProperty = DependencyProperty.Register(nameof(SignBrush), typeof(Brush), typeof(DialogWindow));

    public static readonly DependencyProperty FooterProperty = DependencyProperty.Register(nameof(Footer), typeof(object), typeof(DialogWindow));

    private Border? _shade;

    public DialogWindow()
    {
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/CoreLauncher;component/Controls/PageStyles.xaml", UriKind.Relative) });
        Style = (Style)Resources["DialogStyle"];
        SetResourceReference(SignBrushProperty, "BoltBrush");
        CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => Close()));
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 52, ResizeBorderThickness = default, GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = default, UseAeroCaptionButtons = false });
    }

    public string Sign
    {
        get => (string)GetValue(SignProperty);
        set => SetValue(SignProperty, value);
    }

    public Brush? SignBrush
    {
        get => (Brush?)GetValue(SignBrushProperty);
        set => SetValue(SignBrushProperty, value);
    }

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        DarkTitleBar.Apply(this);
        DarkTitleBar.Round(this);
        if (Owner?.Content is Grid behind)
        {
            _shade = new Border { Background = new SolidColorBrush(Color.FromArgb(0x99, 0x08, 0x04, 0x10)) };
            Grid.SetColumnSpan(_shade, Math.Max(1, behind.ColumnDefinitions.Count));
            Grid.SetRowSpan(_shade, Math.Max(1, behind.RowDefinitions.Count));
            behind.Children.Add(_shade);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        (_shade?.Parent as Panel)?.Children.Remove(_shade);
        base.OnClosed(e);
    }
}
