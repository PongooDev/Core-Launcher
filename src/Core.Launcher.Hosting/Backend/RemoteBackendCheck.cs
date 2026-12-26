using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Core.Launcher.Hosting.Backend;

/// <summary>
/// What checking a backend found: whether the game can use it, one sentence saying so, and which Core-Backend it is (the
/// version, and the commit so two backends of one version can be told apart). NewestBuild is the changelist of the newest
/// Fortnite build it knows, null from a Core-Backend that doesn't say, which 14.50's first ones and all older ones don't.
/// </summary>
public sealed record RemoteBackendStatus(bool Reachable, string Message, string? Version = null, string? Commit = null, int? NewestBuild = null);

/// <summary>
/// Checks a friend's Core-Backend with GET /core/api/status, the one route Core-Backend answers other PCs without a
/// login. An older Core-Backend without it answers its JSON 404, which still means a Core-Backend is there.
/// </summary>
public static class RemoteBackendCheck
{
    public const string StatusPath = "/core/api/status";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public static HttpClient CreateHttpClient() => new(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = Timeout }) { Timeout = Timeout };

    public static async Task<RemoteBackendStatus> CheckAsync(HttpClient http, BackendEndpoint endpoint, CancellationToken cancellation = default)
    {
        try
        {
            using var response = await http.GetAsync(endpoint.Url + StatusPath, cancellation);
            var body = await response.Content.ReadAsStringAsync(cancellation);
            if (response.StatusCode == HttpStatusCode.OK && Read(body, "name") == "Core-Backend")
            {
                var version = Read(body, "version");
                var commit = Read(body, "commit");
                var name = string.IsNullOrWhiteSpace(version) ? "Core-Backend" : $"Core-Backend {version}";
                return new(true, $"{name}{(string.IsNullOrWhiteSpace(commit) ? "" : $" ({commit})")} is answering at {endpoint}", version, commit, ReadNumber(body, "newestBuild"));
            }

            if (response.StatusCode == HttpStatusCode.NotFound && Read(body, "errorCode")?.StartsWith("errors.com.epicgames.", StringComparison.Ordinal) == true)
            {
                return new(true, $"An older Core-Backend is answering at {endpoint}");
            }

            return new(false, $"Something answered at {endpoint} (HTTP {(int)response.StatusCode}), but it isn't Core-Backend. Check the address and port.");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellation.IsCancellationRequested)
        {
            return new(false, Describe(exception, endpoint));
        }
    }

    private static string Describe(Exception exception, BackendEndpoint endpoint)
    {
        var socket = exception.InnerException as SocketException ?? exception.InnerException?.InnerException as SocketException;
        if (exception.InnerException is System.Security.Authentication.AuthenticationException)
        {
            return $"{endpoint} answered, but its certificate isn't valid for {endpoint.Host} or isn't trusted. An https:// backend needs a real certificate for its host name (e.g. from Let's Encrypt).";
        }

        return socket?.SocketErrorCode switch
        {
            SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => $"Couldn't find {endpoint.Host}: check the address.",
            SocketError.ConnectionRefused => $"Nothing is accepting connections at {endpoint}. Your friend needs Core-Backend running with remote access on (admin panel → Friends), and the port right.",
            _ when exception is TaskCanceledException || socket?.SocketErrorCode == SocketError.TimedOut =>
                $"{endpoint} didn't answer within {Timeout.TotalSeconds:0} s. Check the address, that your friend turned on remote access, and (over the internet) that they forwarded TCP port {endpoint.Port} and allowed Node.js through Windows Firewall.",
            _ => $"Couldn't reach {endpoint}: {exception.Message}",
        };
    }

    private static string? Read(string json, string property) => Read(json, property, value => value.ValueKind == JsonValueKind.String ? value.GetString() : null);

    private static int? ReadNumber(string json, string property) => Read(json, property, value => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : (int?)null);

    private static T? Read<T>(string json, string property, Func<JsonElement, T?> read)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(property, out var value) ? read(value) : default;
        }
        catch (JsonException)
        {
            return default;
        }
    }
}
