using System.IO;
using System.Text;
using System.Text.Json;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Logging;

namespace Core.Launcher.Hosting.Servers;

/// <summary>
/// Sends this PC's servers' logs to this PC's Core-Backend, whose admin panel shows them (Core-Backend,
/// src/admin/serverlogs.js). The backend keeps them in memory only and hides addresses, ids and tokens from other devices.
/// A friend's backend gets nothing, and a backend that refuses them (an older one) is left alone.
/// </summary>
public sealed class ServerLogRelay(HttpClient http, Func<BackendEndpoint?> ownBackend) : IAsyncDisposable
{
    public const string Path = "/admin/api/server-logs";

    /// <summary>What the backend keeps of each server.</summary>
    internal const int MaxLines = 2000;
    private const int MaxCharacters = 1_000_000;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private sealed class Feed(int server, LogChannel channel)
    {
        public int Server { get; } = server;
        public LogChannel Channel { get; } = channel;
        public Queue<string> Pending { get; } = new();

        /// <summary>The backend has none of this log, or lines went missing: send what the tab holds.</summary>
        public bool Whole { get; set; } = true;
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<int, Feed> _feeds = [];
    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;
    private BackendEndpoint? _backend;
    private string? _startedAt;
    private bool _refused;

    public void Start() => _loop = Task.Run(async () =>
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token))
            {
                await SendAsync(_stop.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
    });

    public void Follow(int server, LogChannel channel)
    {
        var feed = new Feed(server, channel);
        lock (_gate)
        {
            _feeds[server] = feed;
        }

        channel.LineWritten += (_, line) =>
        {
            lock (_gate)
            {
                feed.Pending.Enqueue(line);
                if (feed.Pending.Count > MaxLines)
                {
                    feed.Pending.Dequeue();
                }
            }
        };
    }

    /// <summary>Sends what the servers wrote since the last time.</summary>
    internal async Task SendAsync(CancellationToken cancellation = default)
    {
        var backend = ownBackend();
        if (backend != _backend)
        {
            (_backend, _startedAt, _refused) = (backend, null, false);
            SendWholeLogs();
        }

        if (backend is null || _refused)
        {
            return;
        }

        List<Feed> feeds;
        lock (_gate)
        {
            feeds = [.. _feeds.Values];
        }

        foreach (var feed in feeds)
        {
            bool whole;
            IReadOnlyList<string> lines;
            lock (_gate)
            {
                whole = feed.Whole;
                lines = [.. feed.Pending];
                feed.Pending.Clear();
                feed.Whole = false;
            }

            if (whole)
            {
                lines = feed.Channel.Snapshot();
            }

            if (lines.Count > 0 && !await PostAsync(backend, feed, whole, Newest(lines), cancellation))
            {
                lock (_gate)
                {
                    feed.Whole = true;
                }

                return;
            }
        }
    }

    private async Task<bool> PostAsync(BackendEndpoint backend, Feed feed, bool whole, IReadOnlyList<string> lines, CancellationToken cancellation)
    {
        try
        {
            var body = JsonSerializer.Serialize(new { servers = new[] { new { id = feed.Server, name = feed.Channel.Name, reset = whole, lines } } });
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(backend.Url + Path, content, cancellation);
            if ((int)response.StatusCode is >= 400 and < 500)
            {
                // An older one: 404, or 413 for a long log, which its body limit meets before the missing route. Asking again
                // every two seconds would only fill its log.
                _refused = true;
                return false;
            }

            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
            var startedAt = answer.RootElement.GetProperty("startedAt").GetString();
            if (_startedAt is not null && _startedAt != startedAt)
            {
                // It restarted between two sends and has forgotten the logs.
                SendWholeLogs();
            }

            _startedAt = startedAt;
            return true;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or KeyNotFoundException or InvalidOperationException
            || (exception is TaskCanceledException && !cancellation.IsCancellationRequested))
        {
            return false;
        }
    }

    private void SendWholeLogs()
    {
        lock (_gate)
        {
            foreach (var feed in _feeds.Values)
            {
                feed.Whole = true;
            }
        }
    }

    private static List<string> Newest(IReadOnlyList<string> lines)
    {
        var first = lines.Count;
        for (var characters = 0; first > 0 && lines.Count - first < MaxLines && (characters += lines[first - 1].Length) <= MaxCharacters; first--)
        {
        }

        return [.. lines.Skip(first)];
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
    }
}
