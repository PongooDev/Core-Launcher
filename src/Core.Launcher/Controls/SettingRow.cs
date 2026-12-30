using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Core.Launcher;

/// <summary>
/// One line of a settings page: what it is on the left (<c>Header</c>, with a short <see cref="Hint"/>), its control on
/// the right. <see cref="Wide"/> gives the control the room, for paths and addresses. A click on the text flips a switch.
/// </summary>
public sealed class SettingRow : HeaderedContentControl
{
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(nameof(Hint), typeof(string), typeof(SettingRow), new PropertyMetadata(""));

    public static readonly DependencyProperty MoreProperty = DependencyProperty.Register(nameof(More), typeof(string), typeof(SettingRow), new PropertyMetadata(""));

    public static readonly DependencyProperty WideProperty = DependencyProperty.Register(nameof(Wide), typeof(bool), typeof(SettingRow), new PropertyMetadata(false));

    static SettingRow()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SettingRow), new FrameworkPropertyMetadata(typeof(SettingRow)));
        FocusableProperty.OverrideMetadata(typeof(SettingRow), new FrameworkPropertyMetadata(false));
    }

    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <summary>The long version, behind the small sign beside the header.</summary>
    public string More
    {
        get => (string)GetValue(MoreProperty);
        set => SetValue(MoreProperty, value);
    }

    public bool Wide
    {
        get => (bool)GetValue(WideProperty);
        set => SetValue(WideProperty, value);
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        if (newContent is Control control)
        {
            NameContent(control);
            Cursor = control is ToggleButton ? Cursors.Hand : null;
            if (control is ToggleButton { Content: null })
            {
                // The switch keeps room for its own text, which the row has: without it the switch ends where the row does.
                control.Margin = new Thickness(0, 0, -10, 0);
            }
        }
    }

    protected override void OnHeaderChanged(object oldHeader, object newHeader)
    {
        base.OnHeaderChanged(oldHeader, newHeader);
        if (Content is Control control)
        {
            NameContent(control);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        // The switch takes its own clicks: what arrives here was beside it.
        if (!e.Handled && Content is ToggleButton { IsEnabled: true } toggle)
        {
            toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, toggle.IsChecked != true);
            toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, toggle));
            e.Handled = true;
        }
    }

    /// <summary>A screen reader says the row's text for the control.</summary>
    private void NameContent(Control control)
    {
        if (Header is string header && AutomationProperties.GetName(control).Length == 0)
        {
            AutomationProperties.SetName(control, header);
        }
    }
}
