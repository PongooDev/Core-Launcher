using System.Net;
using System.Text;
using System.Text.Json;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher.Tests;

public sealed class ServerLogRelayTests
{
    private sealed class Backend : HttpMessageHandler
    {
        public string StartedAt { get; set; } = "first";
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public List<string> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("http://127.0.0.1:5700/admin/api/server-logs", request.RequestUri?.ToString());
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var server = body.RootElement.GetProperty("servers")[0];
            var lines = server.GetProperty("lines").EnumerateArray().Select(line => line.GetString()).ToList();
            Sent.Add($"{server.GetProperty("id").GetInt32()} {server.GetProperty("name").GetString()}{(server.GetProperty("reset").GetBoolean() ? " whole" : "")}: "
                + (lines.Count > 3 ? $"{lines.Count} lines, {lines[0]} to {lines[^1]}" : string.Join(", ", lines)));
            return new HttpResponseMessage(Status) { Content = new StringContent($$"""{"startedAt":"{{StartedAt}}"}""", Encoding.UTF8, "application/json") };
        }

        public List<string> Take()
        {
            var sent = Sent.ToList();
            Sent.Clear();
            return sent;
        }
    }

    private readonly Backend _backend = new();
    private BackendEndpoint? _own = BackendEndpoint.Local(5700);

    [Fact]
    public async Task TheWholeLogGoesFirstThenWhatIsNew()
    {
        await using var relay = new ServerLogRelay(new HttpClient(_backend), () => _own);
        using var one = new LogChannel("Server 1");
        using var two = new LogChannel("Server 2");
        one.Write("early");
        relay.Follow(1, one);
        relay.Follow(2, two);
        await relay.SendAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["1 Server 1 whole: early"], _backend.Take());

        one.Write("a\nb");
        two.Write("other");
        await relay.SendAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["1 Server 1: a, b", "2 Server 2: other"], _backend.Take());
        await relay.SendAsync(TestContext.Current.CancellationToken);
        Assert.Empty(_backend.Take());
    }

    [Fact]
    public async Task ARestartedOrUnreachableBackendGetsTheWholeLogAgain()
    {
        await using var relay = new ServerLogRelay(new HttpClient(_backend), () => _own);
        using var one = new LogChannel("Server 1");
        relay.Follow(1, one);
        one.Write("a");
        await relay.SendAsync(TestContext.Current.CancellationToken);
        one.Write("b");
        _backend.StartedAt = "second";
        await relay.SendAsync(TestContext.Current.CancellationToken);
        await relay.SendAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["1 Server 1 whole: a", "1 Server 1: b", "1 Server 1 whole: a, b"], _backend.Take());

        one.Write("c");
        _backend.Status = HttpStatusCode.InternalServerError;
        await relay.SendAsync(TestContext.Current.CancellationToken);
        _backend.Status = HttpStatusCode.OK;
        await relay.SendAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["1 Server 1: c", "1 Server 1 whole: a, b, c"], _backend.Take());
    }

    [Fact]
    public async Task AFriendsOrAnOlderBackendGetsNothing()
    {
        _own = null;
        await using var relay = new ServerLogRelay(new HttpClient(_backend), () => _own);
        using var one = new LogChannel("Server 1");
        relay.Follow(1, one);
        one.Write("a");
        await relay.SendAsync(TestContext.Current.CancellationToken);
        Assert.Empty(_backend.Take());

        _own = BackendEndpoint.Local(5700);
        _backend.Status = HttpStatusCode.NotFound;
        await relay.SendAsync(TestContext.Current.CancellationToken);
        await relay.SendAsync(TestContext.Current.CancellationToken);
        Assert.Single(_backend.Take());
    }

    /// <summary>A backend without the route answers 413 to a long log: its body limit comes first.</summary>
    [Fact]
    public async Task ABackendThatRefusesALongLogIsLeftAlone()
    {
        await using var relay = new ServerLogRelay(new HttpClient(_backend), () => _own);
        using var one = new LogChannel("Server 1");
        relay.Follow(1, one);
        one.Write("a");
        _backend.Status = HttpStatusCode.RequestEntityTooLarge;
        await relay.SendAsync(TestContext.Current.CancellationToken);
        await relay.SendAsync(TestContext.Current.CancellationToken);
        Assert.Single(_backend.Take());
    }

    [Fact]
    public async Task OnlyTheNewestLinesOfALongLogAreSent()
    {
        await using var relay = new ServerLogRelay(new HttpClient(_backend), () => _own);
        using var one = new LogChannel("Server 1");
        relay.Follow(1, one);
        for (var line = 1; line <= 3000; line++)
        {
            one.Write($"{line}");
        }

        await relay.SendAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["1 Server 1 whole: 2000 lines, 1001 to 3000"], _backend.Take());
    }
}
