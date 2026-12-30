using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Processes;

namespace Core.Launcher;

/// <summary>
/// The player's wins, eliminations and matches on the backend they play on. Read when the card comes into view and when a game
/// ended, never while one runs and never on a timer.
/// </summary>
public sealed partial class StatsViewModel(LauncherHost host, HttpClient http) : ObservableObject
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(1);

    private string? _readFor;
    private DateTime _readAt;
    private Task _reading = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Wins))]
    [NotifyPropertyChangedFor(nameof(Eliminations))]
    [NotifyPropertyChangedFor(nameof(Matches))]
    [NotifyPropertyChangedFor(nameof(HasStats))]
    public partial PlayerStats? Stats { get; set; }

    /// <summary>Why there are no numbers; empty when there are.</summary>
    [ObservableProperty]
    public partial string Note { get; set; } = "Your stats show once your backend runs.";

    public bool HasStats => Stats is not null;

    public string Wins => Text(Stats?.Wins);

    public string Eliminations => Text(Stats?.Eliminations);

    public string Matches => Text(Stats?.Matches);

    private static string Text(long? number) => number?.ToString("N0") ?? "-";

    /// <param name="again">Reads even when the numbers are only a moment old: a match may have ended since.</param>
    /// <remarks>Who asks while a read is going gets that one: when it is over, the numbers are the new ones.</remarks>
    public Task RefreshAsync(bool again = false) => _reading.IsCompleted ? _reading = ReadAsync(again) : _reading;

    private async Task ReadAsync(bool again)
    {
        var login = host.Settings.PlayerName.Trim();
        if (host.Clients.Count > 0)
        {
            return;
        }

        if (login.Length == 0 || host.PlayerBackend is not { } backend)
        {
            Show(null, login.Length == 0 ? "Enter your player name first." : "Your stats show once your backend runs.", null);
            return;
        }

        var wanted = $"{backend.Url}|{login}";
        if (!again && wanted == _readFor && DateTime.UtcNow - _readAt < Fresh)
        {
            return;
        }

        var password = host.Settings.Password.Trim();
        var signIn = await BackendAuthClient.SignInAsync(http, backend, login, password.Length > 0 ? password : LaunchArguments.Password);
        var stats = signIn is { AccessToken: { } token, AccountId: { } account } ? await BackendStats.ReadAsync(http, backend, token, account) : null;
        Show(stats, stats is not null ? "" : signIn.Result.Succeeded ? "This backend has no stats to show." : "Couldn't sign in to read your stats.", wanted);
    }

    private void Show(PlayerStats? stats, string note, string? readFor) => (Stats, Note, _readFor, _readAt) = (stats, note, readFor, DateTime.UtcNow);
}
