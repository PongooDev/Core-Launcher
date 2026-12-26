using System.Net;
using System.Text;
using System.Text.Json;
using Core.Launcher.Hosting.Backend;

namespace Core.Launcher.Tests;

/// <summary>Settings → Backend, Remote admin panel: the switch, the password and the role on the running backend.</summary>
public sealed class RemoteAdminTests
{
    private static readonly BackendEndpoint Own = BackendEndpoint.Local(5599);

    [Fact]
    public async Task APasswordComesFirstThenTheSwitch()
    {
        var backend = new FakeBackend();
        var page = new RemoteAdminViewModel(new HttpClient(backend), () => Own);
        await page.RefreshAsync();
        Assert.False(page.CanTurnOn);
        Assert.Equal("Set password", page.PasswordButton);
        Assert.Equal("helper", page.Role?.Id);

        page.Password = "short";
        Assert.False(page.SetPasswordCommand.CanExecute(null));
        page.Password = "LongEnough1";
        await page.SetPasswordCommand.ExecuteAsync(null);
        Assert.Equal("", page.Password);
        Assert.True(page.CanTurnOn);

        page.On = true;
        Assert.True(backend.On);
        Assert.Contains("192.168.1.20:5599/admin", page.Message);
        page.Role = page.Roles.Single(role => role.Id == "viewer");
        Assert.Equal("viewer", backend.Role);
        page.On = false;
        Assert.False(backend.On);
        Assert.All(backend.Requests, path => Assert.Equal("http://127.0.0.1:5599/admin/api/remote-admin", path));
    }

    [Fact]
    public async Task ReadingItChangesNothing()
    {
        var backend = new FakeBackend { HasPassword = true, On = true, Role = "manager" };
        var page = new RemoteAdminViewModel(new HttpClient(backend), () => Own);
        await page.RefreshAsync();
        Assert.True(page.On);
        Assert.Equal("manager", page.Role?.Id);
        Assert.Equal(0, backend.Writes);
    }

    [Fact]
    public async Task ARefusalPutsTheSwitchBackAndSaysWhy()
    {
        var backend = new FakeBackend { HasPassword = true, Refuse = "Not now" };
        var page = new RemoteAdminViewModel(new HttpClient(backend), () => Own);
        await page.RefreshAsync();
        page.On = true;
        Assert.False(page.On);
        Assert.True(page.Failed);
        Assert.Equal("Not now", page.Message);
    }

    [Fact]
    public async Task AnOlderBackendOrNoneSaysSo()
    {
        var old = new RemoteAdminViewModel(new HttpClient(new FakeBackend { Missing = true }), () => Own);
        await old.RefreshAsync();
        Assert.False(old.CanChange);
        Assert.Equal("This needs a newer Core-Backend.", old.Message);

        var none = new RemoteAdminViewModel(new HttpClient(new FakeBackend()), () => null);
        await none.RefreshAsync();
        Assert.False(none.CanChange);
    }

    [Fact]
    public async Task OnThroughAnotherSignInItSaysSoAndCanBeTurnedOff()
    {
        var backend = new FakeBackend { On = true };
        var page = new RemoteAdminViewModel(new HttpClient(backend), () => Own);
        await page.RefreshAsync();
        Assert.StartsWith("On.", page.Message);
        Assert.DoesNotContain("enter the password", page.Message);
        Assert.True(page.CanTurnOn);
        page.On = false;
        Assert.False(backend.On);
        Assert.False(page.CanTurnOn);
    }

    [Fact]
    public async Task ABackendThatStartsOrStopsWhileThePageIsOpenIsNoticed()
    {
        BackendEndpoint? own = null;
        var backend = new FakeBackend { HasPassword = true };
        var page = new RemoteAdminViewModel(new HttpClient(backend), () => own);
        await page.RefreshAsync();
        Assert.False(page.CanChange);

        own = Own;
        page.FollowBackend();
        Assert.True(page.CanChange);
        page.FollowBackend();
        Assert.Single(backend.Requests);

        own = null;
        page.FollowBackend();
        Assert.False(page.CanChange);
    }

    [Fact]
    public void OnWithoutRemoteAccessSaysNobodyCanReachIt()
    {
        var state = new RemoteAdminState(true, true, "helper", [], RemoteAccess: false, []);
        Assert.Contains("turn on remote access", RemoteAdminViewModel.Describe(state));
    }

    [Fact]
    public async Task ARealBackendAnswersTheSame()
    {
        if (Environment.GetEnvironmentVariable("CORE_REMOTE_ADMIN_TEST_PORT") is not { } port)
        {
            return;
        }

        using var http = BackendRemoteAdmin.CreateHttpClient();
        var own = BackendEndpoint.Local(int.Parse(port, System.Globalization.CultureInfo.InvariantCulture));
        var state = await BackendRemoteAdmin.ChangeAsync(http, own, on: false, password: "FromTheLauncher1", role: "manager", cancellation: TestContext.Current.CancellationToken);
        Assert.Equal((false, true, "manager"), (state.On, state.HasPassword, state.Role));
        state = await BackendRemoteAdmin.ChangeAsync(http, own, on: true, cancellation: TestContext.Current.CancellationToken);
        Assert.True(state.On);
        await Assert.ThrowsAsync<RemoteAdminException>(() => BackendRemoteAdmin.ChangeAsync(http, own, password: "short", cancellation: TestContext.Current.CancellationToken));
    }

    private sealed class FakeBackend : HttpMessageHandler
    {
        public bool On { get; set; }

        public bool HasPassword { get; set; }

        public string Role { get; set; } = "helper";

        public string? Refuse { get; init; }

        public bool Missing { get; init; }

        public int Writes { get; private set; }

        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            if (Missing)
            {
                return Answer(HttpStatusCode.NotFound, new { errorCode = "errors.com.epicgames.common.not_found", errorMessage = "Sorry" });
            }

            if (request.Method == HttpMethod.Post)
            {
                Writes++;
                if (Refuse is not null)
                {
                    return Answer(HttpStatusCode.BadRequest, new { errorCode = "errors.x", errorMessage = Refuse });
                }

                using var reader = new StreamReader(request.Content!.ReadAsStream(cancellationToken));
                using var change = JsonDocument.Parse(reader.ReadToEnd());
                HasPassword |= change.RootElement.TryGetProperty("password", out _);
                On = change.RootElement.TryGetProperty("on", out var on) ? on.GetBoolean() : On;
                Role = change.RootElement.TryGetProperty("role", out var role) ? role.GetString()! : Role;
            }

            return Answer(HttpStatusCode.OK, new
            {
                on = On, hasPassword = HasPassword, role = Role, roles = new[] { new { id = "viewer", name = "Viewer" }, new { id = "helper", name = "Helper" }, new { id = "manager", name = "Manager" } },
                remoteAccess = true, publicAddress = "", lanAddresses = new[] { "192.168.1.20" }, port = 5599,
            });
        }

        private static Task<HttpResponseMessage> Answer(HttpStatusCode status, object body) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") });
    }
}
