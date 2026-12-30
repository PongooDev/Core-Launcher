using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Logging;

namespace Core.Launcher;

/// <summary>Send logs, invite a friend and the player's stats, for any page and for Corey's answers.</summary>
public sealed partial class MainViewModel
{
    public StatsViewModel Stats => field ??= new StatsViewModel(_host, _host.RemoteAdminHttp);

    /// <summary>
    /// Packs the newest logs, cleaned (<see cref="LogRedactor"/>), into a zip in Downloads, shows it in Explorer and opens the
    /// bug report page. Nothing is uploaded: the player drags the file in.
    /// </summary>
    [RelayCommand]
    public async Task SendLogsAsync()
    {
        if (await PackLogsAsync() is not { } bundle)
        {
            return;
        }

        Toast($"{Path.GetFileName(bundle.Path)} is in your Downloads. Drag it into your report.", "GoodBrush");
        Open(CoreLinks.ReportBug);
        Process.Start("explorer.exe", $"/select,\"{bundle.Path}\"")?.Dispose();
    }

    /// <summary>Only the zip, for whoever opens something else afterwards. Null when it couldn't be written (a message says why).</summary>
    public async Task<LogBundleResult?> PackLogsAsync(string? folder = null)
    {
        var build = _host.Settings.FindSelectedBuild();
        var about = Diagnostics(
            Version,
            $"{RuntimeInformation.OSDescription} · .NET {Environment.Version}",
            _host.Paths.Root,
            build is null ? "none" : $"{build.Name} (CL-{build.Changelist})",
            string.Join(" · ", new[] { BackendSummary, BackendDetail }.Where(part => part.Length > 0)),
            string.Join(" · ", new[] { ServersSummary, ServersDetail }.Where(part => part.Length > 0)),
            _host.Paths.Logs);
        var logins = _host.Clients.Select(client => client.Login).ToList();
        try
        {
            return await Task.Run(() => SupportLogs.Write(_host.Paths, _host.Settings, logins, about, folder));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            _host.Log.Write($"Send logs: {exception.Message}");
            Toast($"Couldn't make the zip: {Explain.Why(exception)}", "BadBrush");
            return null;
        }
    }

    [RelayCommand]
    public async Task InviteFriendAsync()
    {
        if (await MakeInviteAsync() is { } invite)
        {
            new InvitePrompt(invite, UsingRemote, () => OpenAdminPage(Invite.FriendsPage)) { Owner = Application.Current.MainWindow }.ShowDialog();
        }
    }

    /// <summary>Null when the backend couldn't say how friends reach it (a message says why).</summary>
    internal async Task<Invite?> MakeInviteAsync()
    {
        var build = SelectedBuild?.Name;
        if (UsingRemote)
        {
            return Invite.Friends(build, _host.Settings.Backend.Remote.Address);
        }

        if (_host.Backend.LocalEndpoint is not { } own)
        {
            Toast("Your backend isn't running yet. Try again once it is.", "BusyBrush");
            return null;
        }

        try
        {
            return Invite.Own(build, await BackendRemoteAdmin.ReadAsync(_host.RemoteAdminHttp, own));
        }
        catch (RemoteAdminException exception)
        {
            Toast(exception.Message, "BadBrush");
            return null;
        }
    }

    /// <summary>The own backend's admin panel at one of its pages ("#/friends"); nothing when it isn't open to this PC.</summary>
    public void OpenAdminPage(string page)
    {
        if (_host.Backend.AdminPanelUrl is { } panel)
        {
            Open(panel + page);
        }
    }
}
