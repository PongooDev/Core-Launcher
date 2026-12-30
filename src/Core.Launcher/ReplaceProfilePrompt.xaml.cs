using System.Windows;

namespace Core.Launcher;

/// <summary>Replace a profile or cancel: Enter and Escape cancel.</summary>
public partial class ReplaceProfilePrompt : DialogWindow
{
    internal ReplaceProfilePrompt(string question, string message)
    {
        InitializeComponent();
        (Title, Message.Text) = (question, message);
    }

    public static bool Ask(Window owner, string question, string message) => new ReplaceProfilePrompt(question, message) { Owner = owner }.ShowDialog() == true;

    private void OnReplace(object sender, RoutedEventArgs e) => DialogResult = true;
}
