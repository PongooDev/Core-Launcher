using System.ComponentModel;
using System.IO;
using System.Windows;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher;

/// <summary>
/// Offers the Windows Firewall rules hosting for other PCs needs (Core-Backend #538): which ports, for what, and on which
/// kinds of network, before anything changes. "Open these ports" runs the one elevated step; "Skip" changes nothing.
/// </summary>
public partial class FirewallPrompt : Window
{
    private readonly LauncherHost _host;
    private readonly FirewallPlan _plan;

    // Cancelled when the window closes, so backing out never leads to a Windows prompt afterwards.
    private readonly CancellationTokenSource _closed = new();

    private FirewallPrompt(LauncherHost host, HostingFirewallStatus status)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        _host = host;
        _plan = status.Plan;
        Message.Text = host.Settings.Backend.UseRemote
            ? $"Your servers host for {host.BackendDescription}, so its players connect to this PC. Windows Firewall blocks them until these ports are open: without them a player on another PC gets stuck on the loading screen and is sent back to the lobby."
            : "Remote access is on in your backend's admin panel, so friends connect to this PC. Windows Firewall blocks them until these ports are open: without them a friend gets stuck on the loading screen and is sent back to the lobby.";
        Rules.ItemsSource = status.Plan.Rules.Select(rule => $"•  {rule.Describe()}").ToList();
        Profiles.Text = status.Plan.ProfilesReason;
        if (status.State is { BlockedPrograms.Count: > 0 } state)
        {
            Blocked.Text = $"Windows Firewall also blocks {string.Join(" and ", state.BlockedPrograms)} (a declined \"Allow access\" prompt leaves such a rule), and a block wins over these rules: remove it under Windows Security → Firewall → Allow an app through firewall.";
            Blocked.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Shows the prompt; true when the player asked not to be asked again.</summary>
    public static bool Ask(Window owner, LauncherHost host, HostingFirewallStatus status)
    {
        var prompt = new FirewallPrompt(host, status) { Owner = owner };
        prompt.ShowDialog();
        return prompt.DontAsk.IsChecked == true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed.Cancel();
        base.OnClosed(e);
    }

    private async void OnOpen(object sender, RoutedEventArgs e)
    {
        Open.IsEnabled = false;
        Error.Text = "";
        try
        {
            if (await _host.OpenFirewallAsync(_plan, _closed.Token))
            {
                DialogResult = true;
                return;
            }

            Error.Text = "Windows didn't add the rules (the administrator prompt was declined, or the change failed).";
        }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            Error.Text = $"Couldn't add the rules ({exception.Message}).";
        }

        Open.IsEnabled = true;
    }
}
