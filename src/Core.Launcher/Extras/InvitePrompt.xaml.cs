using System.Runtime.InteropServices;
using System.Windows;
using Core.Launcher.Hosting.Backend;

namespace Core.Launcher;

/// <summary>Shows what a friend needs before it is copied, so the player sees that their address is in it.</summary>
public partial class InvitePrompt : Window
{
    private readonly Action _openPanel;

    public InvitePrompt(Invite invite, bool friendsBackend, Action openPanel)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        _openPanel = openPanel;
        Message.Text = invite.Text;
        Problem.Text = invite.Problem;
        Message.Visibility = Copy.Visibility = Shown(invite.Text.Length > 0);
        // For a friend's backend the other line says whose address it is.
        Warning.Visibility = Shown(invite.Text.Length > 0 && !friendsBackend);
        Problem.Visibility = Shown(invite.Problem.Length > 0);
        Panel.Visibility = Shown(invite.PanelHelps);
    }

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Message.Text);
            Copy.Content = "Copied";
        }
        catch (ExternalException)
        {
            // Another program holds the clipboard: the text is marked, so Ctrl+C or another click does it.
            Message.Focus();
            Message.SelectAll();
        }
    }

    private void OnPanel(object sender, RoutedEventArgs e) => _openPanel();
}
