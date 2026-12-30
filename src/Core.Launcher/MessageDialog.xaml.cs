using System.Windows;

namespace Core.Launcher;

/// <summary>A message with one button, or a question with two, in the launcher's own dialog.</summary>
public partial class MessageDialog : DialogWindow
{
    private static bool _showing;

    internal MessageDialog(string title, string text, string yes, string? no, string sign, bool bad)
    {
        InitializeComponent();
        (Title, Message.Text, Yes.Content, No.Content, Sign) = (title, text, yes, no, sign);
        No.Visibility = no is null ? Visibility.Collapsed : Visibility.Visible;
        Yes.IsCancel = no is null;
        if (bad)
        {
            SetResourceReference(SignBrushProperty, "BadBrush");
        }
    }

    /// <summary>Says something; <paramref name="bad"/> when it went wrong.</summary>
    public static void Tell(Window? owner, string title, string text, bool bad = false) => Show(owner, title, text, "OK", null, bad ? "Error" : "Info", bad);

    /// <summary>True for <paramref name="yes"/>, which Enter presses; Escape and closing it say no.</summary>
    public static bool Ask(Window? owner, string title, string text, string yes, string no, string sign = "Info") => Show(owner, title, text, yes, no, sign, bad: false);

    private static bool Show(Window? owner, string title, string text, string yes, string? no, string sign, bool bad)
    {
        // What went wrong may be the drawing itself, or this very dialog: then Windows' own box says it.
        if (_showing)
        {
            return Plain(title, text, no is not null, bad);
        }

        _showing = true;
        try
        {
            var dialog = new MessageDialog(title, text, yes, no, sign, bad);
            if (owner is { IsVisible: true })
            {
                dialog.Owner = owner;
            }
            else
            {
                (dialog.WindowStartupLocation, dialog.ShowInTaskbar) = (WindowStartupLocation.CenterScreen, true);
            }

            return dialog.ShowDialog() == true;
        }
        catch (Exception)
        {
            return Plain(title, text, no is not null, bad);
        }
        finally
        {
            _showing = false;
        }
    }

    private static bool Plain(string title, string text, bool question, bool bad) =>
        MessageBox.Show(text, title, question ? MessageBoxButton.YesNo : MessageBoxButton.OK, bad ? MessageBoxImage.Error : MessageBoxImage.Information) == MessageBoxResult.Yes;

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
}
