using System.Diagnostics;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Discord;

/// <summary>
/// The launcher's Discord Rich Presence (CoreV2 #467): the build and what the player is doing, with the time since their game
/// started, or the servers hosted here and how many play on them. Never who they are or where they play. It follows the launcher's own events: each <see cref="LauncherHost.Changed"/> works the
/// activity out again (a game starting or exiting, the settings saved) and <see cref="DiscordPresence"/> sends it when it
/// differs. While the player's game runs, whether they're in the lobby or in a match comes from Core-Backend's
/// <see cref="BackendPresence"/>, one long-poll request at a time that the backend answers when that changes. Party size and
/// the playlist aren't shown: the backend tells neither without the player's own sign-in. Does nothing
/// without <see cref="DiscordPresence.ApplicationId"/>, or with Settings → Discord off.
/// </summary>
public sealed class RichPresence : IAsyncDisposable
{
    /// <summary>A backend answering the unchanged state sooner than this isn't waiting for a change: the next ask waits this long.</summary>
    private static readonly TimeSpan QuickAnswer = TimeSpan.FromSeconds(5);

    /// <summary>How often the players on the servers here are counted again, on the server pool's own tick.</summary>
    private static readonly TimeSpan CountInterval = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxRetry = TimeSpan.FromSeconds(60);

    private readonly LauncherHost _host;
    private readonly DiscordPresence _discord;
    private readonly HttpClient _http;
    private readonly Lock _gate = new();
    private readonly HashSet<string> _failures = [];
    private Game? _game;
    private (int Servers, int? Players) _hosting;
    private long _countedAt;
    private bool _started;
    private bool _disposed;
    private bool _dirty;
    private bool _refreshing;

    internal RichPresence(LauncherHost host, DiscordPresence discord, HttpClient http)
    {
        _host = host;
        _discord = discord;
        _http = http;
    }

    /// <summary>The launcher has Core's Discord application id; without it the setting does nothing.</summary>
    public bool Available => _discord.Enabled;

    /// <summary>Starts following the launcher (the app calls it once its window is up); nothing happens without an application id.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (!_discord.Enabled || _started || _disposed)
            {
                return;
            }

            _started = true;
        }

        _host.Changed += Refresh;
        _host.Servers.Ticked += CountAgain;
        Refresh();
    }

    /// <summary>The player is back on the launcher: shows the status again if Discord was started or restarted meanwhile.</summary>
    public void Reconnect()
    {
        if (_host.Settings.DiscordRichPresence)
        {
            _discord.Reconnect();
        }
    }

    private void CountAgain()
    {
        if (!_host.Servers.Enabled || !_host.Settings.DiscordRichPresence || Stopwatch.GetElapsedTime(_countedAt) < CountInterval)
        {
            return;
        }

        _countedAt = Stopwatch.GetTimestamp();
        var hosting = CountHosting();
        lock (_gate)
        {
            if (hosting == _hosting)
            {
                return;
            }
        }

        Refresh();
    }

    private (int Servers, int? Players) CountHosting()
    {
        if (!_host.Servers.Enabled)
        {
            return (0, null);
        }

        var ready = _host.Servers.Slots.Where(slot => slot.State == ServerState.Ready).ToList();
        var counts = ready.Select(_host.ServerPlayers).OfType<SessionPlayers>().ToList();
        return (ready.Count, counts.Count > 0 ? counts.Sum(players => players.Current) : null);
    }

    /// <summary>
    /// Works the activity out again and shows it when it changed. Called on any thread, the host's Changed among them
    /// (which it may raise holding its own lock): the work runs on one task at a time, and a call while it runs makes it
    /// go round once more, so the last activity shown is always the latest state's.
    /// </summary>
    public void Refresh()
    {
        lock (_gate)
        {
            if (!_started || _disposed)
            {
                return;
            }

            _dirty = true;
            if (_refreshing)
            {
                return;
            }

            _refreshing = true;
        }

        _ = Task.Run(RefreshAll);
    }

    private void RefreshAll()
    {
        while (true)
        {
            lock (_gate)
            {
                if (!_dirty || _disposed)
                {
                    _refreshing = false;
                    return;
                }

                _dirty = false;
            }

            try
            {
                Update();
            }
            catch (Exception exception)
            {
                // Never let the presence stop following the launcher; say why once per kind of failure.
                if (_failures.Add(exception.GetType().Name))
                {
                    _host.Log.Write($"Discord Rich Presence: {exception.Message}");
                }
            }
        }
    }

    private void Update()
    {
        var settings = _host.Settings;
        var clients = _host.Clients;
        var client = settings.DiscordRichPresence
            ? clients.FirstOrDefault(session => string.Equals(session.Login, settings.PlayerName, StringComparison.OrdinalIgnoreCase)) ?? clients.FirstOrDefault()
            : null;

        Game? stopped = null;
        Game? started = null;
        Game? game;
        PresenceFacts facts;
        var hosting = settings.DiscordRichPresence ? CountHosting() : default;
        lock (_gate)
        {
            _hosting = hosting;
            if (_game is { } current && current.Session != client)
            {
                stopped = current;
                _game = null;
            }

            if (client is not null && _game is null)
            {
                _game = started = new Game(client, VersionOf(client.Game.Build)) { BackendCanSay = _host.Backend.Endpoint is not null };
            }

            game = _game;
            facts = game is null
                ? new PresenceFacts(PresenceStage.Launcher, settings.FindSelectedBuild() is { } selected ? KnownBuilds.VersionOf(selected.Changelist) : null)
                : new PresenceFacts(PresenceText.Stage(game.Activity, game.BackendCanSay, game.WasOnline, game.Session.Game.HasWindow), game.Version, new DateTimeOffset(game.Session.Game.StartedAt, TimeSpan.Zero),
                    game.Activity == PlayerActivity.Match ? game.Mode : null);
        }

        stopped?.Stop.Cancel();
        if (started is not null && _host.Backend.Endpoint is { } backend)
        {
            _ = Task.Run(() => WatchAsync(started, backend, own: !_host.UsingRemote));
        }

        if (!settings.DiscordRichPresence)
        {
            _discord.Show(null);
            return;
        }

        _discord.Show(PresenceText.Activity(facts with { Servers = hosting.Servers, Players = hosting.Players }));
    }

    /// <summary>"6.30" for a build Core knows, else its branch's version ("14.60"); null when neither is known.</summary>
    internal static string? VersionOf(BuildSettings build) =>
        KnownBuilds.VersionOf(build.Changelist) ?? (BuildVersion.Read(build.Path)?.ShortName is { Length: > 0 } version ? version : null);

    /// <summary>
    /// Follows the player's state on the backend while their game runs: each answer is a change (or the backend's wait
    /// running out), so this asks again at once. A backend without the route ends it (the activity says "In the
    /// game" throughout); one that can't be reached is asked again after 5 s, doubling up to 60 s.
    /// </summary>
    private async Task WatchAsync(Game game, BackendEndpoint backend, bool own)
    {
        var after = PlayerActivity.Unknown;
        var failures = 0;
        var token = game.Stop.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var asked = Stopwatch.GetTimestamp();
                var read = await BackendPresence.ReadAsync(_http, backend, game.Session.Login, after, token);
                if (read.Unsupported)
                {
                    lock (_gate)
                    {
                        game.BackendCanSay = false;
                    }

                    Refresh();
                    return;
                }

                if (read.Presence is not { } presence)
                {
                    ++failures;
                    await Task.Delay(Retry(failures), token);
                    continue;
                }

                failures = 0;
                var mode = presence.Activity == PlayerActivity.Match && own
                    ? after == PlayerActivity.Match ? game.Mode : await ModeAsync(game, backend, token)
                    : null;
                lock (_gate)
                {
                    game.Activity = presence.Activity;
                    game.Mode = mode;
                    game.WasOnline |= presence.Activity is PlayerActivity.Lobby or PlayerActivity.Match;
                }

                Refresh();
                Reconnect();
                if (presence.Activity == after && Stopwatch.GetElapsedTime(asked) < QuickAnswer)
                {
                    await Task.Delay(QuickAnswer, token);
                }

                after = presence.Activity;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>The mode of the match the player just went into, from this PC's backend; null when it isn't certain.</summary>
    private async Task<string?> ModeAsync(Game game, BackendEndpoint backend, CancellationToken cancellation)
    {
        if (await _host.ListSessionsAsync(backend, cancellation) is not { } sessions)
        {
            return null;
        }

        var slots = _host.Servers.Slots;
        ServerAssignment? Own(string login) => slots.FirstOrDefault(slot => string.Equals(_host.ServerLogin(slot.Instance), login, StringComparison.OrdinalIgnoreCase)) is { } slot
            ? _host.ServerHosting(slot)
            : null;
        var creativeInside = KnownBuilds.HasCreative(game.Session.Game.Build.Changelist) && !slots.Any(slot => _host.ServerHosting(slot)?.Playlist?.Playlist == KnownBuilds.Creative.Playlist);
        return MatchMode.Of(sessions, Own, creativeInside);
    }

    internal static TimeSpan Retry(int failures) =>
        TimeSpan.FromTicks(Math.Min(MaxRetry.Ticks, FirstRetry.Ticks << Math.Min(failures - 1, 8)));

    public async ValueTask DisposeAsync()
    {
        Game? game;
        bool started;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            started = _started;
            game = _game;
            _game = null;
        }

        if (started)
        {
            _host.Changed -= Refresh;
            _host.Servers.Ticked -= CountAgain;
        }

        game?.Stop.Cancel();
        await _discord.DisposeAsync();
        _http.Dispose();
    }

    /// <summary>The game the presence is about, and what the backend last said about it.</summary>
    private sealed class Game(ClientSession session, string? version)
    {
        public ClientSession Session { get; } = session;

        public string? Version { get; } = version;

        public CancellationTokenSource Stop { get; } = new();

        public PlayerActivity Activity { get; set; } = PlayerActivity.Unknown;

        /// <summary>False once the backend turned out to be one without the presence route.</summary>
        public bool BackendCanSay { get; set; } = true;

        /// <summary>The game has been in the lobby or a match.</summary>
        public bool WasOnline { get; set; }

        public string? Mode { get; set; }
    }
}
