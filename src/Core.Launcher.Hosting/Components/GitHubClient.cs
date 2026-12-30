using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Core.Launcher.Hosting.Components;

public sealed record ReleaseAsset(string Name, long Size, string? Sha256, string DownloadUrl);

public sealed record Release(string Tag, DateTimeOffset PublishedAt, IReadOnlyList<ReleaseAsset> Assets)
{
    public ReleaseAsset? Asset(string name) => Assets.FirstOrDefault(asset => asset.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A file of a repository at a commit: its path with forward slashes, git's hash of it (<see cref="GitHubClient.BlobSha"/>) and its size.</summary>
public sealed record RepositoryFile(string Path, string Sha, long Size);

/// <summary>The few GitHub REST calls the launcher makes, all unauthenticated (60 requests an hour).</summary>
public sealed class GitHubClient
{
    private readonly HttpClient _http;
    private readonly TimeSpan _answerTimeout;

    /// <param name="answerTimeout">Overrides <see cref="Downloads.AnswerTimeout"/> (tests).</param>
    public GitHubClient(HttpClient http, TimeSpan? answerTimeout = null)
    {
        _http = http;
        _answerTimeout = answerTimeout ?? Downloads.AnswerTimeout;
    }

    public HttpClient Http => _http;

    /// <summary>
    /// How long GitHub gets to say which version is newest, when shorter than usual: at the launcher's start, which has a
    /// version to go on with. Null for the usual time.
    /// </summary>
    public TimeSpan? Patience { get; set; }

    /// <summary>Whether GitHub didn't answer in time since this was last set to false.</summary>
    public bool Unanswered { get; set; }

    private async Task<HttpResponseMessage> NewestAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        try
        {
            return await Downloads.AnswerAsync(_http, request, cancellation, Patience is { } patience && patience < _answerTimeout ? patience : _answerTimeout);
        }
        catch (NoAnswerException)
        {
            Unanswered = true;
            throw;
        }
    }

    public static HttpClient CreateHttpClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Core-Launcher", typeof(GitHubClient).Assembly.GetName().Version?.ToString(3) ?? "0"));
        return http;
    }

    /// <summary>The repository's latest release (drafts and pre-releases excluded by GitHub), or null when it has none.</summary>
    public async Task<Release?> LatestReleaseAsync(string repository, CancellationToken cancellation)
    {
        using var request = Api($"repos/{repository}/releases/latest", "application/vnd.github+json");
        using var response = await NewestAsync(request, cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return ParseRelease(await response.Content.ReadAsStringAsync(cancellation));
    }

    /// <summary>The default branch's name and its head commit.</summary>
    public async Task<(string Branch, string Commit)> DefaultBranchHeadAsync(string repository, CancellationToken cancellation)
    {
        // Side by side: HEAD is the default branch's head, whatever the branch is called.
        async Task<string> Ask(string path, string accept)
        {
            using var request = Api(path, accept);
            using var response = await NewestAsync(request, cancellation);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(cancellation);
        }

        var about = Ask($"repos/{repository}", "application/vnd.github+json");
        var commit = Ask($"repos/{repository}/commits/HEAD", "application/vnd.github.sha");
        await Task.WhenAll(about, commit);
        using var document = JsonDocument.Parse(await about);
        return (document.RootElement.GetProperty("default_branch").GetString()!, (await commit).Trim());
    }

    /// <summary>
    /// The source archive (zip) of a tag or commit; it holds one top folder named after the repository and commit. From
    /// github.com, not the API's zipball, which counts towards the 60 requests an hour.
    /// </summary>
    public static string SourceArchiveUrl(string repository, string reference) => $"https://github.com/{repository}/archive/{Uri.EscapeDataString(reference)}.zip";

    /// <summary>Every file of the repository at a tag or commit, in one request; <see cref="InvalidDataException"/> when GitHub doesn't list them all.</summary>
    public async Task<IReadOnlyList<RepositoryFile>> FilesAsync(string repository, string reference, CancellationToken cancellation)
    {
        using var request = Api($"repos/{repository}/git/trees/{Uri.EscapeDataString(reference)}?recursive=1", "application/vnd.github+json");
        using var response = await CompressedAsync(request, _answerTimeout, cancellation);
        await using var content = await ContentAsync(response, cancellation);
        using var document = await JsonDocument.ParseAsync(content, cancellationToken: cancellation);
        if (document.RootElement.GetProperty("truncated").GetBoolean())
        {
            throw new InvalidDataException("GitHub's list of files is cut short");
        }

        var files = new List<RepositoryFile>();
        foreach (var entry in document.RootElement.GetProperty("tree").EnumerateArray())
        {
            var path = entry.GetProperty("path").GetString()!;
            switch (entry.GetProperty("mode").GetString())
            {
                case "040000":
                    break;
                case "100644" or "100755":
                    files.Add(new RepositoryFile(path, entry.GetProperty("sha").GetString()!, entry.GetProperty("size").GetInt64()));
                    break;
                default:
                    throw new InvalidDataException($"{path} is a link or a submodule");
            }
        }

        return files;
    }

    /// <summary>A file's content at a tag or commit, refused unless it has the size and hash git lists for it. Not a request the API counts.</summary>
    public async Task<byte[]> FileAsync(string repository, string reference, RepositoryFile file, CancellationToken cancellation)
    {
        var path = string.Join('/', file.Path.Split('/').Select(Uri.EscapeDataString));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://raw.githubusercontent.com/{repository}/{Uri.EscapeDataString(reference)}/{path}");
        using var response = await CompressedAsync(request, Downloads.StallTimeout, cancellation);
        await using var content = await ContentAsync(response, cancellation);
        var bytes = new byte[file.Size];
        var read = await content.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellation);
        if (read != bytes.Length || await content.ReadAsync(new byte[1], cancellation) != 0 || BlobSha(new MemoryStream(bytes)) != file.Sha)
        {
            throw new InvalidDataException($"{file.Path} isn't the file GitHub lists");
        }

        return bytes;
    }

    /// <summary>Git's hash of a file: the SHA-1 of "blob", its size and its content.</summary>
    public static string BlobSha(Stream content)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        hash.AppendData(Encoding.ASCII.GetBytes($"blob {content.Length}\0"));
        var buffer = new byte[262144];
        int read;
        while ((read = content.Read(buffer)) > 0)
        {
            hash.AppendData(buffer, 0, read);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    public static Release ParseRelease(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var assets = new List<ReleaseAsset>();
        if (root.TryGetProperty("assets", out var list))
        {
            foreach (var asset in list.EnumerateArray())
            {
                var digest = asset.TryGetProperty("digest", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                assets.Add(new ReleaseAsset(
                    asset.GetProperty("name").GetString()!,
                    asset.GetProperty("size").GetInt64(),
                    digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : null,
                    asset.GetProperty("browser_download_url").GetString()!));
            }
        }

        var published = root.TryGetProperty("published_at", out var date) && date.ValueKind == JsonValueKind.String
            ? date.GetDateTimeOffset()
            : DateTimeOffset.MinValue;
        return new Release(root.GetProperty("tag_name").GetString()!, published, assets);
    }

    /// <summary>Downloads a release asset, refusing it unless its size and (when GitHub gives one) SHA-256 match.</summary>
    /// <param name="attempts">How many times to try; with a SHA-256 to check, each goes on where the one before broke off.</param>
    /// <param name="received">As <see cref="DownloadOptions.Received"/>.</param>
    public Task DownloadAssetAsync(ReleaseAsset asset, string destination, IProgress<string>? progress, CancellationToken cancellation, int attempts = 1, Action<long, long?>? received = null) =>
        Downloads.FileAsync(_http, asset.DownloadUrl, destination, asset.Size, asset.Sha256, progress, cancellation, attempts: attempts, received: received);

    // The game data is JSON, which gzip makes ten times smaller. Asked for here only: a compressed answer has no known length,
    // which the other downloads show and check.
    private async Task<HttpResponseMessage> CompressedAsync(HttpRequestMessage request, TimeSpan timeout, CancellationToken cancellation)
    {
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        var response = await Downloads.AnswerAsync(_http, request, cancellation, timeout);
        try
        {
            return response.EnsureSuccessStatusCode();
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static async Task<Stream> ContentAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        var content = await response.Content.ReadAsStreamAsync(cancellation);
        return response.Content.Headers.ContentEncoding.Contains("gzip") ? new GZipStream(content, CompressionMode.Decompress) : content;
    }

    private static HttpRequestMessage Api(string path, string accept)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/{path}");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        return request;
    }
}
