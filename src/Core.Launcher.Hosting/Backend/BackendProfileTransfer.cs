using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Core.Launcher.Hosting.Backend;

/// <summary>What an account has on a backend, in the numbers a player knows it by; null for an account with none yet.</summary>
public sealed record ProfileSummary(int? BattleRoyaleLevel, int? SaveTheWorldLevel, long Vbucks, int Cosmetics)
{
    public override string ToString() => string.Join(" · ", new[]
    {
        BattleRoyaleLevel is { } br ? $"Battle Royale level {br}" : null,
        SaveTheWorldLevel is { } stw ? $"Save the World level {stw}" : null,
        string.Create(CultureInfo.InvariantCulture, $"{Vbucks:N0} V-Bucks"),
        Cosmetics == 1 ? "1 cosmetic" : string.Create(CultureInfo.InvariantCulture, $"{Cosmetics:N0} cosmetics"),
    }.Where(part => part is not null));
}

/// <summary>What a backend says about moving profiles: the newest format it reads, and the signed-in account there.</summary>
public sealed record ProfileTransferInfo(int FormatVersion, long MaxBytes, string Account, bool InGame, ProfileSummary? Summary);

/// <summary>A copy the backend made of an account's profile before it was replaced.</summary>
/// <param name="Restored">Made when an older backup was put back, instead of when a moved profile came in.</param>
public sealed record ProfileBackup(string Id, DateTimeOffset Created, bool Restored, ProfileSummary? Summary);

/// <summary>The player's account on their own backend, and its backups, newest first.</summary>
public sealed record OwnProfile(string Account, bool InGame, ProfileSummary? Summary, IReadOnlyList<ProfileBackup> Backups);

/// <summary>A profile put in place of an account's: what the account has now, and how many things the backend didn't know and left out.</summary>
public sealed record ReplacedProfile(ProfileSummary? Summary, int LeftOut);

public enum ProfileTransferKind
{
    /// <summary>From the friend's backend to the player's own.</summary>
    Retrieve,

    /// <summary>From the player's own backend to the friend's.</summary>
    Import,
}

public enum ProfileRequestState
{
    Waiting,
    Allowed,
    Refused,
    Expired,
    Cancelled,
    Done,
}

/// <summary>
/// The player's request to a friend's backend. <paramref name="Key"/> is this launcher's alone; <paramref name="Code"/> is
/// what the player tells the host when the account there has no password.
/// </summary>
public sealed record ProfileRequest(string Id, string Key, string? Code, ProfileRequestState State, DateTimeOffset ExpiresAt);

/// <summary>A player's request on this PC's own backend, for its host to allow or refuse.</summary>
public sealed record HostedProfileRequest(string Id, ProfileTransferKind Kind, bool Waiting, string DisplayName, string Address, bool NeedsCode, DateTimeOffset ExpiresAt);

/// <summary>A refusal or failure while moving a profile, in words for the player, with the backend's error code when it gave one.</summary>
public sealed class ProfileTransferException(string message, string? errorCode = null, int statusCode = 0) : Exception(message)
{
    private const string Prefix = "errors.com.epicgames.core.profile_transfer.";

    public string? ErrorCode { get; } = errorCode;

    public int StatusCode { get; } = statusCode;

    /// <summary>The account's game is running on that backend: the same request works once it is closed.</summary>
    public bool InGame => ErrorCode == Prefix + "in_game";
}

/// <summary>
/// Core-Backend's profile moves (services/core/profiletransfer.js): a player's profile taken from a friend's backend to
/// their own, or brought there from it, each time only after the friend's yes. The player signs in to each backend with
/// their account there (<see cref="BackendAuthClient.SignInAsync"/>); the profile goes through this launcher as the
/// backend wrote it, and the receiving backend checks it, backs up what it replaces and keeps the account's own name.
/// The host's side is the admin panel's API, which answers this PC only.
/// </summary>
public static class BackendProfileTransfer
{
    public const string BasePath = "/core/api/profile-transfer/v1";
    public const string HostPath = "/admin/api/profile-transfers";
    public const string KeyHeader = "X-Core-Transfer-Key";

    /// <summary>The most a profile can be here, whatever a backend sends (its own limit is 48 MB).</summary>
    public const int MaxBytes = 64 * 1024 * 1024;

    /// <summary>A profile with every storm shield's build takes a while over a home connection's upload.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(5);

    public static HttpClient CreateHttpClient() => new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        Timeout = RequestTimeout,
        MaxResponseContentBufferSize = MaxBytes,
    };

    public static async Task<ProfileTransferInfo> InfoAsync(HttpClient http, BackendEndpoint backend, string token, CancellationToken cancellation = default)
    {
        using var answer = await JsonAsync(http, Request(HttpMethod.Get, backend, BasePath, token), backend, cancellation);
        var root = answer.RootElement;
        return new ProfileTransferInfo(IntOf(root, "formatVersion") ?? 0, LongOf(root, "maxBytes") ?? 0, TextOf(root, "account") ?? "", IsTrue(root, "inGame"), SummaryOf(root));
    }

    /// <summary>Asks the friend, as the host of that backend.</summary>
    public static async Task<ProfileRequest> AskAsync(HttpClient http, BackendEndpoint backend, string token, ProfileTransferKind kind, CancellationToken cancellation = default)
    {
        var request = Request(HttpMethod.Post, backend, $"{BasePath}/requests", token);
        request.Content = Json(new { kind = Name(kind) });
        using var answer = await JsonAsync(http, request, backend, cancellation);
        var root = answer.RootElement;
        if (TextOf(root, "id") is not { Length: > 0 } id || TextOf(root, "key") is not { Length: > 0 } key)
        {
            throw new ProfileTransferException($"{backend} answered the request with something else than a request. Is it a Core-Backend?");
        }

        return new ProfileRequest(id, key, TextOf(root, "code"), StateOf(root), DateOf(root, "expiresAt"));
    }

    /// <summary>The request as it is now.</summary>
    public static async Task<ProfileRequest> StateAsync(HttpClient http, BackendEndpoint backend, string token, ProfileRequest request, CancellationToken cancellation = default)
    {
        using var answer = await JsonAsync(http, Request(HttpMethod.Get, backend, RequestPath(request), token, request.Key), backend, cancellation);
        return request with { State = StateOf(answer.RootElement), ExpiresAt = DateOf(answer.RootElement, "expiresAt") };
    }

    public static async Task WithdrawAsync(HttpClient http, BackendEndpoint backend, string token, ProfileRequest request, CancellationToken cancellation = default)
    {
        using var response = await SendAsync(http, Request(HttpMethod.Delete, backend, RequestPath(request), token, request.Key), backend, cancellation);
    }

    /// <summary>The profile, once, after the friend's yes to <see cref="ProfileTransferKind.Retrieve"/>.</summary>
    public static Task<byte[]> FetchAsync(HttpClient http, BackendEndpoint backend, string token, ProfileRequest request, CancellationToken cancellation = default) =>
        ReadProfileAsync(http, Request(HttpMethod.Get, backend, $"{RequestPath(request)}/profile", token, request.Key), backend, cancellation);

    /// <summary>The profile in place of the account's there, once, after the friend's yes to <see cref="ProfileTransferKind.Import"/>.</summary>
    public static Task<ReplacedProfile> SendAsync(HttpClient http, BackendEndpoint backend, string token, ProfileRequest request, byte[] profile, CancellationToken cancellation = default) =>
        PutProfileAsync(http, Request(HttpMethod.Post, backend, $"{RequestPath(request)}/profile", token, request.Key), backend, profile, cancellation);

    /// <summary>The player's account on this PC's own backend.</summary>
    public static async Task<OwnProfile> OwnAsync(HttpClient http, BackendEndpoint own, string token, CancellationToken cancellation = default)
    {
        using var answer = await JsonAsync(http, Request(HttpMethod.Get, own, $"{BasePath}/own", token), own, cancellation);
        return OwnOf(answer.RootElement);
    }

    public static Task<byte[]> ReadOwnAsync(HttpClient http, BackendEndpoint own, string token, CancellationToken cancellation = default) =>
        ReadProfileAsync(http, Request(HttpMethod.Get, own, $"{BasePath}/own/profile", token), own, cancellation);

    /// <summary>The profile in place of the player's on this PC's own backend, which backs that one up first.</summary>
    public static Task<ReplacedProfile> ReplaceOwnAsync(HttpClient http, BackendEndpoint own, string token, byte[] profile, CancellationToken cancellation = default) =>
        PutProfileAsync(http, Request(HttpMethod.Post, own, $"{BasePath}/own/profile", token), own, profile, cancellation);

    public static async Task<OwnProfile> RestoreOwnAsync(HttpClient http, BackendEndpoint own, string token, string backupId, CancellationToken cancellation = default)
    {
        using var answer = await JsonAsync(http, Request(HttpMethod.Post, own, $"{BasePath}/own/backups/{Uri.EscapeDataString(backupId)}/restore", token), own, cancellation);
        return OwnOf(answer.RootElement);
    }

    /// <summary>The players' requests on this PC's own backend; null when it is an older one without them.</summary>
    public static async Task<IReadOnlyList<HostedProfileRequest>?> HostedAsync(HttpClient http, BackendEndpoint own, CancellationToken cancellation = default)
    {
        try
        {
            using var answer = await JsonAsync(http, Request(HttpMethod.Get, own, HostPath, null), own, cancellation);
            return HostedOf(answer.RootElement);
        }
        catch (ProfileTransferException exception) when (exception.StatusCode == 404)
        {
            return null;
        }
    }

    public static async Task<IReadOnlyList<HostedProfileRequest>> AnswerAsync(HttpClient http, BackendEndpoint own, string requestId, bool allow, string? code, CancellationToken cancellation = default)
    {
        var request = Request(HttpMethod.Post, own, $"{HostPath}/requests/{Uri.EscapeDataString(requestId)}/{(allow ? "allow" : "refuse")}", null);
        request.Content = Json(new { code = code ?? "" });
        using var answer = await JsonAsync(http, request, own, cancellation);
        return HostedOf(answer.RootElement);
    }

    /// <summary>The player's words for a refused request: the backend's own for its refusals, and plain ones for an older backend.</summary>
    public static string Describe(HttpStatusCode status, string? errorCode, string? errorMessage, BackendEndpoint backend) => (status, errorCode) switch
    {
        (HttpStatusCode.NotFound, null or "errors.com.epicgames.common.not_found") =>
            $"{backend} can't move profiles yet: it needs a newer Core-Backend. Ask its host to update.",
        (HttpStatusCode.Unauthorized, _) => $"{backend} didn't accept the sign-in. Check the account name and password, then try again.",
        (HttpStatusCode.RequestEntityTooLarge, _) when string.IsNullOrWhiteSpace(errorMessage) => $"{backend} (or what it is reached through) didn't take a profile this large.",
        _ when !string.IsNullOrWhiteSpace(errorMessage) => errorMessage!,
        _ => $"{backend} answered HTTP {(int)status}.",
    };

    private static string Name(ProfileTransferKind kind) => kind == ProfileTransferKind.Retrieve ? "retrieve" : "import";

    private static string RequestPath(ProfileRequest request) => $"{BasePath}/requests/{Uri.EscapeDataString(request.Id)}";

    private static HttpRequestMessage Request(HttpMethod method, BackendEndpoint backend, string path, string? token, string? key = null)
    {
        var request = new HttpRequestMessage(method, backend.Url + path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("bearer", token);
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation(KeyHeader, key);
        }

        return request;
    }

    private static StringContent Json(object value) => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    private static async Task<byte[]> ReadProfileAsync(HttpClient http, HttpRequestMessage request, BackendEndpoint backend, CancellationToken cancellation)
    {
        using var response = await SendAsync(http, request, backend, cancellation);
        return await response.Content.ReadAsByteArrayAsync(cancellation);
    }

    private static async Task<ReplacedProfile> PutProfileAsync(HttpClient http, HttpRequestMessage request, BackendEndpoint backend, byte[] profile, CancellationToken cancellation)
    {
        request.Content = new ByteArrayContent(profile);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var answer = await JsonAsync(http, request, backend, cancellation);
        var root = answer.RootElement;
        var leftOut = root.TryGetProperty("dropped", out var dropped) && dropped.ValueKind == JsonValueKind.Object
            ? dropped.EnumerateObject().Sum(entry => entry.Value.ValueKind == JsonValueKind.Number && entry.Value.TryGetInt32(out var count) ? count : 0)
            : 0;
        return new ReplacedProfile(SummaryOf(root), leftOut);
    }

    private static async Task<JsonDocument> JsonAsync(HttpClient http, HttpRequestMessage request, BackendEndpoint backend, CancellationToken cancellation)
    {
        using var response = await SendAsync(http, request, backend, cancellation);
        var body = await response.Content.ReadAsStringAsync(cancellation);
        try
        {
            var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
        }
        catch (JsonException)
        {
            // Told below.
        }

        throw new ProfileTransferException($"{backend} answered with something this launcher can't read. Is it a Core-Backend?");
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage request, BackendEndpoint backend, CancellationToken cancellation)
    {
        HttpResponseMessage response;
        using (request)
        {
            try
            {
                response = await http.SendAsync(request, cancellation);
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException || (exception is TaskCanceledException && !cancellation.IsCancellationRequested))
            {
                throw new ProfileTransferException($"Couldn't reach {backend}: {exception.Message}");
            }
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var (code, message) = BackendAuthClient.ParseError(await response.Content.ReadAsStringAsync(cancellation));
            throw new ProfileTransferException(Describe(response.StatusCode, code, message, backend), code, (int)response.StatusCode);
        }
    }

    private static OwnProfile OwnOf(JsonElement root) => new(TextOf(root, "account") ?? "", IsTrue(root, "inGame"), SummaryOf(root),
        ListOf(root, "backups").Where(backup => TextOf(backup, "id") is not null).Select(backup =>
            new ProfileBackup(TextOf(backup, "id")!, DateOf(backup, "created"), TextOf(backup, "reason") == "restored", SummaryOf(backup))).ToList());

    private static List<HostedProfileRequest> HostedOf(JsonElement root) =>
        ListOf(root, "requests").Where(entry => TextOf(entry, "id") is not null).Select(entry => new HostedProfileRequest(
            TextOf(entry, "id")!,
            TextOf(entry, "kind") == "import" ? ProfileTransferKind.Import : ProfileTransferKind.Retrieve,
            TextOf(entry, "state") == "waiting",
            TextOf(entry, "displayName") ?? "A player",
            TextOf(entry, "address") ?? "",
            IsTrue(entry, "needsCode"),
            DateOf(entry, "expiresAt"))).ToList();

    private static ProfileSummary? SummaryOf(JsonElement root) =>
        root.TryGetProperty("summary", out var summary) && summary.ValueKind == JsonValueKind.Object
            ? new ProfileSummary(IntOf(summary, "battleRoyaleLevel"), IntOf(summary, "saveTheWorldLevel"), LongOf(summary, "vbucks") ?? 0, IntOf(summary, "cosmetics") ?? 0)
            : null;

    private static ProfileRequestState StateOf(JsonElement root) => TextOf(root, "state") switch
    {
        "waiting" => ProfileRequestState.Waiting,
        "allowed" => ProfileRequestState.Allowed,
        "refused" => ProfileRequestState.Refused,
        "cancelled" => ProfileRequestState.Cancelled,
        "done" => ProfileRequestState.Done,
        _ => ProfileRequestState.Expired,
    };

    private static IEnumerable<JsonElement> ListOf(JsonElement root, string name) =>
        root.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Where(entry => entry.ValueKind == JsonValueKind.Object) : [];

    private static DateTimeOffset DateOf(JsonElement element, string name) =>
        DateTimeOffset.TryParse(TextOf(element, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : DateTimeOffset.MinValue;

    private static string? TextOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? IntOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static long? LongOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;

    private static bool IsTrue(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
