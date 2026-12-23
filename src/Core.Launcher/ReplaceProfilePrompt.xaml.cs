using System.Windows;

namespace Core.Launcher;

/// <summary>Replace a profile or cancel: Enter and Escape cancel.</summary>
public partial class ReplaceProfilePrompt : Window
{
    private ReplaceProfilePrompt(string question, string message)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        (Title, Question.Text, Message.Text) = ("Move profile", question, message);
    }

    public static bool Ask(Window owner, string question, string message) => new ReplaceProfilePrompt(question, message) { Owner = owner }.ShowDialog() == true;

    private void OnReplace(object sender, RoutedEventArgs e) => DialogResult = true;
}
