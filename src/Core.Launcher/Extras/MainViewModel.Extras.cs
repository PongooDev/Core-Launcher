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
    /// Report a bug, as a short dialog that opens the right form on GitHub, or helps to post it in the Discord. For Corey too:
    /// <paramref name="words"/> is what the player said of it so far, <paramref name="about"/> what it is about when that is clear.
    /// </summary>
    /// <param name="send">The player asked for it with a click already: it goes straight to the form.</param>
    public void Report(string words = "", ReportAbout? about = null, string? mode = null, IReadOnlyList<string>? crash = null, bool send = false)
    {
        var facts = ReportFacts.Of(_host);
        AskReport?.Invoke(new ReportViewModel(
            facts with { Mode = mode ?? facts.Mode },
            SupportLogs.Redactor(_host.Settings, _host.Clients.Select(client => client.Login)),
            new ReportDoors((part, details) => PackLogsAsync(first: part, report: details, crash: crash), Open, ShowInFolder, Clipboard.SetText),
            words,
            about) { SendsAtOnce = send });
    }

    /// <summary>The report dialog, set by MainWindow.</summary>
    public Action<ReportViewModel>? AskReport { get; set; }

    [RelayCommand]
    private void ReportBug() => Report();

    /// <summary>The report of what Home says went wrong.</summary>
    [RelayCommand]
    private void ReportFailure() => Report(Failure, _failureAbout, crash: _failureLogs);

    [RelayCommand]
    private void AskAboutFailure() => Parts?.Help.Open("Is something broken?");

    /// <summary>
    /// Packs the newest logs, cleaned (<see cref="LogRedactor"/>), into a zip in Downloads and shows it in Explorer.
    /// Nothing is uploaded: the player drags the file to wherever they were asked for it.
    /// </summary>
    [RelayCommand]
    public async Task SendLogsAsync()
    {
        if (await PackLogsAsync() is not { } bundle)
        {
            return;
        }

        Toast($"{Path.GetFileName(bundle.Path)} is in your Downloads. Drag it into your report or message.", "GoodBrush");
        ShowInFolder(bundle.Path);
    }

    internal static void ShowInFolder(string path) => Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose();

    /// <summary>Only the zip, for whoever opens something else afterwards. Null when it couldn't be written (a message says why).</summary>
    public async Task<LogBundleResult?> PackLogsAsync(string? folder = null, ReportAbout first = ReportAbout.Launcher, string report = "", IReadOnlyList<string>? crash = null)
    {
        var build = _host.Settings.FindSelectedBuild();
        var about = Diagnostics(
            Version,
            $"{RuntimeInformation.OSDescription} · .NET {Environment.Version}",
            _host.Paths.Root,
            build is null ? "none" : $"{build.Name} (CL-{build.Changelist})",
            DllSummary,
            string.Join(" · ", new[] { BackendSummary, BackendDetail }.Where(part => part.Length > 0)),
            string.Join(" · ", new[] { ServersSummary, ServersDetail }.Where(part => part.Length > 0)),
            _host.Paths.Logs);
        about = report.Length > 0 ? $"{report}{Environment.NewLine}{Environment.NewLine}{about}" : about;
        var logins = _host.Clients.Select(client => client.Login).ToList();
        try
        {
            return await Task.Run(() => SupportLogs.Write(_host.Paths, _host.Settings, logins, about, folder, first: first, crash: crash));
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
