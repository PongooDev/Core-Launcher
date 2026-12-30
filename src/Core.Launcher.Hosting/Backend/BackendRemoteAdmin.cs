using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Core.Launcher.Hosting.Backend;

/// <summary>What a visitor may see and change in the admin panel (Core-Backend, src/admin/roles.js).</summary>
public sealed record RemoteAdminRole(string Id, string Name);

/// <summary>Core-Backend's remote admin panel as it is now.</summary>
/// <param name="HasPassword">The password a host gives out has been set; the backend never says what it is.</param>
/// <param name="RemoteAccess">Off, the backend drops every other device before the panel's sign-in.</param>
/// <param name="Addresses">This PC's on its networks and, when the host set one, the internet's.</param>
public sealed record RemoteAdminState(bool On, bool HasPassword, string Role, IReadOnlyList<RemoteAdminRole> Roles, bool RemoteAccess, IReadOnlyList<string> Addresses)
{
    /// <summary>The backend's port, and its hosts without it: the internet's (empty when the host set none) and this PC's on its networks.</summary>
    public int Port { get; init; }

    public string PublicAddress { get; init; } = "";

    public IReadOnlyList<string> Networks { get; init; } = [];
}

public sealed class RemoteAdminException(string message) : Exception(message);

/// <summary>
/// Turns the backend's remote admin panel on and off and sets its password and role, over the admin API that answers this
/// PC only. A visitor gets the panel with a role's limits: never files, connections, passwords or starting servers, which
/// stay with this launcher.
/// </summary>
public static class BackendRemoteAdmin
{
    public const string Path = "/admin/api/remote-admin";
    public const int MinPasswordLength = 8;

    public static HttpClient CreateHttpClient() => new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(10),
        MaxResponseContentBufferSize = 1024 * 1024,
    };

    public static Task<RemoteAdminState> ReadAsync(HttpClient http, BackendEndpoint own, CancellationToken cancellation = default) =>
        SendAsync(http, new HttpRequestMessage(HttpMethod.Get, own.Url + Path), cancellation);

    /// <summary>Changes what is given and leaves the rest. The first password makes the sign-in; a new one signs everyone out.</summary>
    public static Task<RemoteAdminState> ChangeAsync(HttpClient http, BackendEndpoint own, bool? on = null, string? password = null, string? role = null, CancellationToken cancellation = default)
    {
        var change = new Dictionary<string, object>();
        if (on is { } value)
        {
            change["on"] = value;
        }

        if (password is not null)
        {
            change["password"] = password;
        }

        if (role is not null)
        {
            change["role"] = role;
        }

        return SendAsync(http, new HttpRequestMessage(HttpMethod.Post, own.Url + Path)
        {
            Content = new StringContent(JsonSerializer.Serialize(change), Encoding.UTF8, "application/json"),
        }, cancellation);
    }

    private static async Task<RemoteAdminState> SendAsync(HttpClient http, HttpRequestMessage request, CancellationToken cancellation)
    {
        try
        {
            using (request)
            using (var response = await http.SendAsync(request, cancellation))
            {
                var body = await response.Content.ReadAsStringAsync(cancellation);
                if (response.IsSuccessStatusCode)
                {
                    return Parse(body);
                }

                var (_, message) = BackendAuthClient.ParseError(body);
                throw new RemoteAdminException(response.StatusCode == HttpStatusCode.NotFound ? "This needs a newer Core-Backend."
                    : string.IsNullOrWhiteSpace(message) ? $"Core-Backend answered HTTP {(int)response.StatusCode}." : message);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException || (exception is TaskCanceledException && !cancellation.IsCancellationRequested))
        {
            throw new RemoteAdminException($"Couldn't reach Core-Backend: {exception.Message}");
        }
    }

    internal static RemoteAdminState Parse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var port = root.GetProperty("port").GetInt32();
            var networks = root.GetProperty("lanAddresses").EnumerateArray().Select(address => address.GetString() ?? "").Where(address => address.Length > 0).ToList();
            var publicAddress = root.GetProperty("publicAddress").GetString() ?? "";
            var hosts = networks.Append(publicAddress).Where(address => address.Length > 0);
            return new RemoteAdminState(
                root.GetProperty("on").GetBoolean(),
                root.GetProperty("hasPassword").GetBoolean(),
                root.GetProperty("role").GetString() ?? "",
                root.GetProperty("roles").EnumerateArray().Select(role => new RemoteAdminRole(role.GetProperty("id").GetString()!, role.GetProperty("name").GetString()!)).ToList(),
                root.GetProperty("remoteAccess").GetBoolean(),
                hosts.Distinct(StringComparer.OrdinalIgnoreCase).Select(host => new BackendEndpoint(host, port).Authority + "/admin").ToList())
            {
                Port = port,
                PublicAddress = publicAddress,
                Networks = networks,
            };
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new RemoteAdminException("Core-Backend answered with something this launcher can't read.");
        }
    }
}
