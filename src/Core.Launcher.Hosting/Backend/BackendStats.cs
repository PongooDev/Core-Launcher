using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Core.Launcher.Hosting.Backend;

/// <summary>A player's Battle Royale career on a backend, over all its playlists.</summary>
public sealed record PlayerStats(long Wins, long Eliminations, long Matches);

/// <summary>
/// The game's own stats route (GET /fortnite/api/stats/accountId/&lt;id&gt;/bulk/window/alltime), asked with the player's own
/// sign-in: [{ name: "br_placetop1_pc_m0_p2", value }], one of each per playlist.
/// </summary>
public static partial class BackendStats
{
    public static string Url(BackendEndpoint backend, string accountId) => $"{backend.Url}/fortnite/api/stats/accountId/{Uri.EscapeDataString(accountId)}/bulk/window/alltime";

    /// <summary>Null when the backend can't say or couldn't be reached.</summary>
    public static async Task<PlayerStats?> ReadAsync(HttpClient http, BackendEndpoint backend, string token, string accountId, CancellationToken cancellation = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Url(backend, accountId));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await http.SendAsync(request, cancellation);
            return response.IsSuccessStatusCode ? Parse(await response.Content.ReadAsStringAsync(cancellation)) : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException || (exception is TaskCanceledException && !cancellation.IsCancellationRequested))
        {
            return null;
        }
    }

    internal static PlayerStats? Parse(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            long wins = 0, eliminations = 0, matches = 0;
            foreach (var stat in json.RootElement.EnumerateArray())
            {
                if (stat.ValueKind != JsonValueKind.Object || !stat.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                    || !stat.TryGetProperty("value", out var number) || number.ValueKind != JsonValueKind.Number || !number.TryGetInt64(out var value) || value < 0
                    || Name().Match(name.GetString()!) is not { Success: true } match)
                {
                    continue;
                }

                switch (match.Groups[1].Value)
                {
                    case "placetop1":
                        wins += value;
                        break;
                    case "kills":
                        eliminations += value;
                        break;
                    default:
                        matches += value;
                        break;
                }
            }

            return new PlayerStats(wins, eliminations, matches);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^br_(placetop1|kills|matchesplayed)_[a-z0-9]+_m0_p\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex Name();
}
