using System.Net;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Invite a friend, what's new and the player's stats.</summary>
public sealed class ExtrasTests
{
    private static readonly RemoteAdminState Network = new(false, false, "", [], RemoteAccess: true, []) { Port = 5595, PublicAddress = "203.0.113.7", Networks = ["192.168.1.20", "169.254.3.3"] };

    [Fact]
    public void AnInviteHasTheLauncherTheAddressAndTheBuild()
    {
        var invite = Invite.Own("Fortnite 14.60", Network);
        Assert.Contains("https://github.com/PongooDev/Core-Launcher/releases/latest", invite.Text);
        Assert.Contains("203.0.113.7:5595", invite.Text);
        Assert.Contains("Or on my network or VPN: 192.168.1.20:5595", invite.Text);
        Assert.DoesNotContain("169.254", invite.Text);
        Assert.Contains("Fortnite 14.60", invite.Text);
        Assert.Equal(("", false), (invite.Problem, invite.PanelHelps));
    }

    [Fact]
    public void AnInviteSaysWhatStillKeepsFriendsOut()
    {
        Assert.Contains("remote access is off", Invite.Own(null, Network with { RemoteAccess = false }).Problem);
        var lan = Invite.Own(null, Network with { PublicAddress = "" });
        Assert.True(lan.PanelHelps);
        Assert.Contains("your own network", lan.Problem);
        Assert.Contains("   On my network or VPN: 192.168.1.20:5595", lan.Text);
        Assert.Equal("", Invite.Own(null, Network with { PublicAddress = "", Networks = [] }).Text);
        Assert.Contains("your friend's address", Invite.Friends("Fortnite 14.60", "203.0.113.9").Problem);
    }

    [Fact]
    public void TheBackendsAnswerGivesThePlainAddresses()
    {
        var state = BackendRemoteAdmin.Parse("""{"on":true,"hasPassword":true,"role":"helper","roles":[],"remoteAccess":true,"publicAddress":"203.0.113.7","lanAddresses":["192.168.1.20"],"port":5600,"path":"/admin"}""");
        Assert.Equal((5600, "203.0.113.7"), (state.Port, state.PublicAddress));
        Assert.Equal(["192.168.1.20"], state.Networks);
        Assert.Equal(["192.168.1.20:5600/admin", "203.0.113.7:5600/admin"], state.Addresses);
    }

    private static readonly IReadOnlyList<News> All = News.Parse("# note\n2.0.0\none\ntwo\nthree\nfour\n\n2.1\nfive\n2.2.0\n");

    [Fact]
    public void NewsIsThreeLinesAVersion()
    {
        Assert.Equal([new Version(2, 0, 0), new Version(2, 1, 0)], All.Select(news => news.Version));
        Assert.Equal(["one", "two", "three"], All[0].Lines);
        Assert.NotEmpty(News.Parse(News.Read()));
        Assert.All(News.Parse(News.Read()), news => Assert.All(news.Lines, line => Assert.InRange(line.Length, 1, 80)));
    }

    [Fact]
    public void NewsShowsOnceAndOnlyWhatIsNew()
    {
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));

        // The very first start has the intro and the tour instead.
        Assert.Null(News.Unseen(look, new Version(2, 0, 0, 0), All));
        Assert.Equal("2.0.0", look.Current.NewsSeen);

        Assert.Null(News.Unseen(look, new Version(2, 0, 5), All));
        Assert.Equal(["five"], News.Unseen(look, new Version(2, 3, 0), All)!.Lines);
        News.Seen(look, new Version(2, 3, 0, 0));
        Assert.Null(News.Unseen(look, new Version(2, 3, 0), All));
        Assert.Null(News.Unseen(new LookStore(folder.Combine("look.json")), new Version(2, 3, 1), All));
    }

    [Fact]
    public void NewsOfAVersionStillToComeStaysBack()
    {
        using var folder = new TempFolder();
        var look = new LookStore(folder.Combine("look.json"));
        look.Change(settings => settings.TourSeen = true);
        Assert.Equal(new Version(2, 0, 0), News.Unseen(look, new Version(2, 0, 9), All)!.Version);
        Assert.Null(News.Unseen(look, new Version(1, 9, 17), All));
    }

    [Fact]
    public void StatsAddUpEveryPlaylist()
    {
        Assert.Equal(new PlayerStats(4, 60, 21), BackendStats.Parse("""
            [{"name":"br_placetop1_pc_m0_p2","value":3},{"name":"br_placetop1_pc_m0_p9","value":1},{"name":"br_placetop10_pc_m0_p2","value":9},
             {"name":"br_kills_pc_m0_p2","value":60},{"name":"br_matchesplayed_pc_m0_p2","value":21},{"name":"br_score_pc_m0_p2","value":5000},{"name":"br_kills_pc_m0_p10","value":"x"},7]
            """));
        Assert.Equal(new PlayerStats(0, 0, 0), BackendStats.Parse("[]"));
        Assert.Null(BackendStats.Parse("{}"));
        Assert.Null(BackendStats.Parse("<html>"));
    }

    [Fact]
    public async Task StatsAreAskedWithThePlayersOwnSignIn()
    {
        var backend = BackendEndpoint.Local(5711);
        var asked = new List<string>();
        using var http = new HttpClient(new Answer(request =>
        {
            asked.Add($"{request.RequestUri!.AbsolutePath} {request.Headers.Authorization?.Scheme}");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.Method == HttpMethod.Post
                    ? """{"access_token":"made-up","expires_in":28800,"account_id":"0123456789abcdef0123456789abcdef"}"""
                    : """[{"name":"br_kills_pc_m0_p2","value":2}]"""),
            };
        }));

        var cancellation = TestContext.Current.CancellationToken;
        var signIn = await BackendAuthClient.SignInAsync(http, backend, "Somebody", "Core", cancellation);
        Assert.Equal("0123456789abcdef0123456789abcdef", signIn.AccountId);
        Assert.Equal(new PlayerStats(0, 2, 0), await BackendStats.ReadAsync(http, backend, signIn.AccessToken!, signIn.AccountId!, cancellation));
        Assert.Equal(["/account/api/oauth/token Basic", "/fortnite/api/stats/accountId/0123456789abcdef0123456789abcdef/bulk/window/alltime Bearer"], asked);

        using var down = new HttpClient(new Answer(_ => throw new HttpRequestException("refused")));
        Assert.Null(await BackendStats.ReadAsync(down, backend, "t", "a", cancellation));
    }

    [Fact]
    public async Task WhoAsksForStatsDuringAReadWaitsForIt()
    {
        using var folder = new TempFolder();
        await using var host = new LauncherHost(new LauncherPaths(folder.Combine("Launcher")));
        var settings = SettingsStore.Clone(host.Settings);
        settings.PlayerName = "Somebody";
        (settings.Backend.UseRemote, settings.Backend.Remote.Address) = (true, "127.0.0.1:5711");
        host.SaveSettings(settings);

        var gate = new TaskCompletionSource();
        var reads = 0;
        using var http = new HttpClient(new Slow(gate.Task, request =>
        {
            reads += request.Method == HttpMethod.Get ? 1 : 0;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.Method == HttpMethod.Post
                    ? """{"access_token":"made-up","expires_in":28800,"account_id":"0123456789abcdef0123456789abcdef"}"""
                    : """[{"name":"br_kills_pc_m0_p2","value":2}]"""),
            };
        }));
        var stats = new StatsViewModel(host, http);
        var first = stats.RefreshAsync(again: true);
        var second = stats.RefreshAsync(again: true);
        Assert.False(second.IsCompleted);
        gate.SetResult();
        await second;
        Assert.Equal((new PlayerStats(0, 2, 0), 1, true), (stats.Stats, reads, first.IsCompleted));
    }

    [Fact]
    public async Task APasswordTheBackendRefusedIsntSentAgainUntilItChanges()
    {
        using var folder = new TempFolder();
        await using var host = new LauncherHost(new LauncherPaths(folder.Combine("Launcher")));
        void Save(string password)
        {
            var settings = SettingsStore.Clone(host.Settings);
            (settings.PlayerName, settings.Password) = ("Player", password);
            (settings.Backend.UseRemote, settings.Backend.Remote.Address) = (true, "127.0.0.1:5711");
            host.SaveSettings(settings);
        }

        Save("wrong");
        var (sent, status) = (0, HttpStatusCode.BadRequest);
        using var http = new HttpClient(new Answer(_ =>
        {
            ++sent;
            return new HttpResponseMessage(status) { Content = new StringContent("{}") };
        }));
        var stats = new StatsViewModel(host, http);
        await stats.RefreshAsync();
        Assert.Contains("didn't accept", stats.Note);
        // As if the card came into view again long after.
        var readAt = typeof(StatsViewModel).GetField("_readAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        readAt.SetValue(stats, DateTime.MinValue);
        await stats.RefreshAsync();
        Assert.Equal(1, sent);

        // Another password, a game that was played, and a backend that was only out of order are asked again.
        Save("another");
        status = HttpStatusCode.InternalServerError;
        readAt.SetValue(stats, DateTime.MinValue);
        await stats.RefreshAsync();
        Assert.DoesNotContain("didn't accept", stats.Note);
        readAt.SetValue(stats, DateTime.MinValue);
        await stats.RefreshAsync();
        Assert.Equal(3, sent);
    }

    [Fact]
    public void LatelySaysTheTimeShortAndTheWordsWhole()
    {
        Assert.Equal(new ActivityLine("14:32", "Settings saved", "[14:32:07.123] Settings saved"), ActivityLine.Of("[14:32:07.123] Settings saved"));
        Assert.Equal(("", "no time"), (ActivityLine.Of("no time").Time, ActivityLine.Of("no time").Text));
        Assert.Equal("[bracket] and more words", ActivityLine.Of("[bracket] and more words").Text);
    }

    /// <summary>Answers from this process, once the gate opens.</summary>
    private sealed class Slow(Task gate, Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await gate;
            return respond(request);
        }
    }

    private sealed class Answer(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
}
