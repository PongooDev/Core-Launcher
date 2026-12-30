using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Native;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>The Move profile page: a profile taken from a friend's backend or brought there, after the friend's yes.</summary>
public sealed class ProfileTransferTests
{
    private const string InGame = "errors.com.epicgames.core.profile_transfer.in_game";
    private readonly FakeBackends _backends = new();
    private readonly List<string> _toasts = [];
    private readonly List<string> _log = [];
    private bool _hasOwn = true;

    private ProfileTransferViewModel Model(bool replace = true, Action? onWait = null)
    {
        var settings = new LauncherSettings { PlayerName = "HereName", Password = "here-secret" };
        settings.Backend.SavedRemotes.Add(new RemoteBackend { Name = "Friend", Address = "friend.test:5700" });
        return new ProfileTransferViewModel(() => _hasOwn ? FakeBackends.Own : null, () => settings, (text, _) => _toasts.Add(text), _log.Add, new HttpClient(_backends))
        {
            ConfirmReplace = (_, message) =>
            {
                _backends.Questions.Add(message);
                return replace;
            },
            Delay = (_, cancellation) =>
            {
                onWait?.Invoke();
                cancellation.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            },
        };
    }

    private async Task<ProfileTransferViewModel> OpenedAsync(bool replace = true, Action? onWait = null)
    {
        var model = Model(replace, onWait);
        await model.OpenAsync();
        model.FriendAccount = "ThereName";
        model.FriendPassword = "there-secret";
        _backends.Sent.Clear();
        return model;
    }

    [Fact]
    public async Task OpeningFillsInTheSavedFriendAndHomesPlayer()
    {
        var model = Model();
        await model.OpenAsync();
        Assert.Equal("friend.test:5700", model.FriendAddress);
        Assert.Equal(("HereName", "here-secret", "HereName"), (model.OwnAccount, model.OwnPassword, model.FriendAccount));
        Assert.Contains("Save the World level 5", model.OwnText);
        Assert.True(model.HasFriends);
        Assert.DoesNotContain(_backends.Sent, sent => sent.StartsWith("friend", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RetrieveWaitsForTheYesThenReplacesTheOwnProfile()
    {
        var waits = 0;
        var model = await OpenedAsync(onWait: () => { if (++waits == 3) { _backends.State = "allowed"; } });
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Equal("", model.Error);
        Assert.StartsWith("Done. Your profile is on your own backend", model.Status);
        Assert.Contains("2 things that backend doesn't know were left out", model.Status);
        Assert.Equal(FakeBackends.FriendProfile, _backends.OwnReceived);
        Assert.Null(_backends.FriendReceived);
        // Asked before the friend was, and both sides named.
        var question = Assert.Single(_backends.Questions);
        Assert.Contains("HereName on your own backend", question);
        Assert.Contains("ThereName's profile from your friend's backend", question);
        Assert.Equal(["friend sign-in ThereName", "own sign-in HereName"], _backends.Sent.Take(2));
        Assert.DoesNotContain("friend DELETE", _backends.Sent);
        Assert.False(model.Busy);
        Assert.Contains("Your profile was moved", _toasts);
        Assert.DoesNotContain(_log, line => line.Contains("secret", StringComparison.Ordinal) || line.Contains(FakeBackends.Key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ImportSendsTheOwnProfileToTheFriend()
    {
        var model = await OpenedAsync(onWait: () => _backends.State = "allowed");
        await model.MoveAsync(ProfileTransferKind.Import);
        Assert.Equal("", model.Error);
        Assert.StartsWith("Done. Your profile is on your friend's backend", model.Status);
        Assert.Equal(FakeBackends.OwnProfile, _backends.FriendReceived);
        Assert.Null(_backends.OwnReceived);
        Assert.Equal("import", _backends.Kind);
        Assert.Contains("ThereName on your friend's backend", _backends.Questions.Single());
    }

    [Fact]
    public async Task CancellingTheQuestionAsksNobody()
    {
        var model = await OpenedAsync(replace: false);
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Null(_backends.Kind);
        Assert.Equal(("", ""), (model.Status, model.Error));
        Assert.Null(_backends.OwnReceived);
    }

    [Theory]
    [InlineData("refused", "refused the request")]
    [InlineData("expired", "didn't answer in time")]
    [InlineData("cancelled", "replaced by a newer one")]
    public async Task WithoutTheYesNothingMoves(string state, string words)
    {
        var model = await OpenedAsync(onWait: () => _backends.State = state);
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Contains(words, model.Error);
        Assert.Contains("Nothing was changed", model.Error);
        Assert.Null(_backends.OwnReceived);
        Assert.DoesNotContain(_backends.Sent, sent => sent.EndsWith("/profile", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(1000, false)]
    public async Task AFriendsBackendThatDoesntAnswerForAMomentIsWaitedFor(int unanswered, bool moves)
    {
        var model = await OpenedAsync(onWait: () => _backends.State = "allowed");
        _backends.FriendLooksWithoutAnswer = unanswered;
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Equal(moves ? FakeBackends.FriendProfile : null, _backends.OwnReceived);
        Assert.Equal(moves ? "" : "Couldn't reach friend.test:5700: No connection could be made.", model.Error);
        Assert.False(model.Busy);
    }

    [Fact]
    public async Task CancelWithdrawsTheRequest()
    {
        ProfileTransferViewModel? model = null;
        model = await OpenedAsync(onWait: () => model!.CancelCommand.Execute(null));
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Contains("friend DELETE", _backends.Sent);
        Assert.Equal("Cancelled. Nothing was changed.", model.Status);
        Assert.Null(_backends.OwnReceived);
    }

    [Fact]
    public async Task CancelWhileTheProfileIsSentDoesntSayThatNothingChanged()
    {
        var model = await OpenedAsync(onWait: () => _backends.State = "allowed");
        _backends.OnFriendReceived = () => model.CancelCommand.Execute(null);
        await model.MoveAsync(ProfileTransferKind.Import);
        Assert.Equal(FakeBackends.OwnProfile, _backends.FriendReceived);
        Assert.Contains("while your profile was being sent", model.Error);
        Assert.Equal("", model.Status);
        Assert.False(model.Busy);
    }

    [Fact]
    public async Task AConnectionLostWhileTheProfileIsSentSaysThatItMayHaveArrived()
    {
        var model = await OpenedAsync(onWait: () => _backends.State = "allowed");
        _backends.OnFriendReceived = () => throw new HttpRequestException("The connection was lost.");
        await model.MoveAsync(ProfileTransferKind.Import);
        Assert.Equal(FakeBackends.OwnProfile, _backends.FriendReceived);
        Assert.Contains("The connection was lost.", model.Error);
        Assert.Contains("it has replaced the one on your friend's backend", model.Error);
    }

    [Fact]
    public async Task ACancelDoesntHideThatFinishOrRestoreReplacedTheProfile()
    {
        var model = await OpenedAsync(onWait: () => { _backends.State = "allowed"; _backends.RefuseOwnOnce = InGame; });
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        _backends.OnOwnReplaced = () => model.CancelCommand.Execute(null);
        _backends.Sent.Clear();
        await model.FinishCommand.ExecuteAsync(null);
        Assert.Equal(FakeBackends.FriendProfile, _backends.OwnReceived);
        Assert.StartsWith("Done. Your profile is on your own backend", model.Status);
        Assert.False(model.CanFinish);
        // The backup it made is listed at once.
        Assert.Equal("own GET /own", _backends.Sent[^1]);

        await model.Backups.Single().RestoreCommand.ExecuteAsync(null);
        Assert.Equal("Your backup is back.", model.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADoneMoveStaysDoneWhenTheOwnProfileCantBeReadAfterIt(bool finish)
    {
        var model = await OpenedAsync(onWait: () => { _backends.State = "allowed"; _backends.RefuseOwnOnce = finish ? InGame : null; });
        _backends.OnOwnReplaced = () => _backends.OwnIsGone = true;
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        if (finish)
        {
            Assert.True(model.CanFinish);
            await model.FinishCommand.ExecuteAsync(null);
        }

        Assert.Equal(FakeBackends.FriendProfile, _backends.OwnReceived);
        Assert.StartsWith("Done. Your profile is on your own backend", model.Status);
        Assert.Equal("", model.Error);
        Assert.False(model.CanFinish);
        Assert.False(model.Busy);
        Assert.Contains("Couldn't reach", model.OwnText);
    }

    [Fact]
    public async Task AnAccountWithoutAPasswordShowsTheCodeToTellTheFriend()
    {
        _backends.Code = "123456";
        var shown = "";
        ProfileTransferViewModel? model = null;
        model = await OpenedAsync(onWait: () => { shown = model!.Code; _backends.State = "allowed"; });
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Equal("123 456", shown);
        Assert.False(model.HasCode);
        Assert.NotNull(_backends.OwnReceived);
    }

    [Fact]
    public async Task AGameThatIsStillOpenIsWaitedFor()
    {
        var waits = 0;
        var model = await OpenedAsync(onWait: () =>
        {
            _backends.State = "allowed";
            _backends.OwnInGame = ++waits is 1 or 2;
        });
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Equal("", model.Error);
        Assert.Equal(3, waits);
        // The one use wasn't spent while the own side couldn't take it.
        Assert.Single(_backends.Sent, "friend GET /requests/r1/profile");
        Assert.Equal(FakeBackends.FriendProfile, _backends.OwnReceived);
    }

    [Fact]
    public async Task AFetchedProfileTheOwnBackendCantTakeYetIsKeptForFinish()
    {
        var model = await OpenedAsync(onWait: () => { _backends.State = "allowed"; _backends.RefuseOwnOnce = InGame; });
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.True(model.CanFinish);
        Assert.Contains("press Finish", model.Error);
        Assert.Null(_backends.OwnReceived);
        await model.FinishCommand.ExecuteAsync(null);
        Assert.False(model.CanFinish);
        Assert.Equal("", model.Error);
        Assert.Equal(FakeBackends.FriendProfile, _backends.OwnReceived);
    }

    [Fact]
    public async Task PlainWordsForAnOlderBackendANewerOneAWrongPasswordAndNoOwnBackend()
    {
        var model = await OpenedAsync();
        _backends.FriendIsOld = true;
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Contains("needs a newer Core-Backend", model.Error);
        _backends.FriendIsOld = false;

        _backends.FriendVersion = 2;
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Contains("newer than yours", model.Error);
        _backends.FriendVersion = 1;

        model.FriendPassword = "wrong";
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Contains("your account on your friend's backend", model.Error);

        model.FriendAddress = FakeBackends.Own.ToString();
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Contains("your own backend", model.Error);

        _hasOwn = false;
        await model.MoveAsync(ProfileTransferKind.Import);
        Assert.Contains("Your own backend isn't running", model.Error);
        Assert.Null(_backends.Kind);
        Assert.False(model.OwnMissing);
        await model.ShowOwnAsync();
        Assert.True(model.OwnMissing);
        Assert.Contains("Your own backend isn't running", model.OwnText);
        _hasOwn = true;
        await model.ShowOwnAsync();
        Assert.False(model.OwnMissing);
    }

    [Fact]
    public async Task RestorePutsABackupBackAfterAYes()
    {
        var model = await OpenedAsync();
        var row = Assert.Single(model.Backups);
        Assert.Equal("Before a moved profile replaced it", row.Why);
        await row.RestoreCommand.ExecuteAsync(null);
        Assert.Contains("own POST /own/backups/b1/restore", _backends.Sent);
        Assert.Equal("Your backup is back.", model.Status);

        var asked = await OpenedAsync(replace: false);
        await asked.Backups.Single().RestoreCommand.ExecuteAsync(null);
        Assert.DoesNotContain("own POST /own/backups/b1/restore", _backends.Sent);
    }

    [Fact]
    public async Task TheHostIsToldOnceAndAllowsOrRefuses()
    {
        _backends.Hosted.Add(("h1", "Visitor", true));
        var model = Model();
        await model.CheckHostedAsync();
        await model.CheckHostedAsync();
        Assert.Single(_toasts);
        Assert.Equal("Move profile (1)", model.NavText);
        var row = Assert.Single(model.Requests);
        Assert.Contains("Visitor wants to copy their profile", row.Title);
        Assert.True(row.NeedsCode);

        row.Code = "000000";
        await row.AllowCommand.ExecuteAsync(null);
        Assert.Equal("That isn't the code", row.Error);
        row.Code = "654321";
        // What is being typed stays through the next look.
        await model.CheckHostedAsync();
        Assert.Same(row, Assert.Single(model.Requests));
        await row.AllowCommand.ExecuteAsync(null);
        Assert.Empty(model.Requests);
        Assert.Equal("Move profile", model.NavText);

        _backends.Hosted.Add(("h2", "Other", false));
        await model.CheckHostedAsync();
        await model.Requests.Single().RefuseCommand.ExecuteAsync(null);
        Assert.Contains("own POST /requests/h2/refuse", _backends.Sent);
    }

    [Fact]
    public async Task AnOlderOwnBackendIsAskedForRequestsOnlyOnce()
    {
        _backends.OwnIsOld = true;
        var model = Model();
        await model.CheckHostedAsync();
        await model.CheckHostedAsync();
        Assert.Single(_backends.Sent);
        // It restarted, perhaps updated.
        _hasOwn = false;
        await model.CheckHostedAsync();
        _hasOwn = true;
        await model.CheckHostedAsync();
        Assert.Equal(2, _backends.Sent.Count);
    }

    /// <summary>
    /// End to end against two real Core-Backends (needs node): the page takes a profile from one to the other after the
    /// host's yes, both ways. Set CORE_BACKEND_DIR to a Core-Backend checkout to run it.
    /// </summary>
    [Fact]
    public async Task AProfileMovesBetweenTwoRealBackends()
    {
        var folder = Environment.GetEnvironmentVariable("CORE_BACKEND_DIR");
        if (string.IsNullOrEmpty(folder))
        {
            Assert.Skip("Set CORE_BACKEND_DIR to a Core-Backend checkout to run this");
        }

        var cancellation = TestContext.Current.CancellationToken;
        using var job = new JobObject();
        using TempFolder friendData = new(), ownData = new();
        await using var friend = await StartAsync(friendData, 5741);
        await using var own = await StartAsync(ownData, 5742);
        var (there, here) = (friend.LocalEndpoint!, own.LocalEndpoint!);
        using var admin = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        await MakeAsync(there, "ThereName", 23);
        await MakeAsync(here, "HereName", 5);

        ProfileTransferViewModel? model = null;
        model = new ProfileTransferViewModel(() => here, () => new LauncherSettings { PlayerName = "HereName" }, (_, _) => { }, _log.Add)
        {
            ConfirmReplace = (_, _) => true,
            Delay = async (_, token) =>
            {
                // The friend's launcher, on the friend's PC.
                foreach (var request in (await BackendProfileTransfer.HostedAsync(admin, there, token))!.Where(request => request.Waiting))
                {
                    await BackendProfileTransfer.AnswerAsync(admin, there, request.Id, true, model!.Code, token);
                }
            },
            OwnAccount = "HereName",
            FriendAccount = "ThereName",
            FriendAddress = there.ToString(),
        };
        await model.MoveAsync(ProfileTransferKind.Retrieve);
        Assert.Equal("", model.Error);
        Assert.Contains("Save the World level 23", model.OwnText);
        Assert.Equal(5, Assert.Single(model.Backups).Details.Contains("level 5", StringComparison.Ordinal) ? 5 : 0);
        await model.RestoreAsync(model.Backups[0]);
        Assert.Contains("Save the World level 5", model.OwnText);
        await model.MoveAsync(ProfileTransferKind.Import);
        Assert.Equal("", model.Error);
        Assert.Contains("Save the World level 5", model.Status);

        async Task<BackendHost> StartAsync(TempFolder data, int port)
        {
            var log = new LogChannel("Launcher");
            var host = new BackendHost(job, new LogChannel("Backend"), log);
            host.Configure(new BackendTarget(true, "node", folder, data.Path, port));
            host.Start();
            Assert.True(await host.WaitReadyAsync(TimeSpan.FromMinutes(4), cancellation), string.Join('\n', log.Snapshot()));
            return host;
        }

        // The admin panel's own calls: an account's first sign-in, then its level.
        async Task MakeAsync(BackendEndpoint backend, string name, int level)
        {
            Assert.True((await BackendAuthClient.SignInAsync(admin, backend, name, "Core", cancellation)).Result.Succeeded);
            using var accounts = JsonDocument.Parse(await admin.GetStringAsync($"{backend.Url}/admin/api/accounts?search={name}", cancellation));
            var id = accounts.RootElement[0].GetProperty("id").GetString();
            using var answer = await admin.PostAsync($"{backend.Url}/admin/api/accounts/{id}/level", new StringContent($$"""{"level":{{level}}}""", Encoding.UTF8, "application/json"), cancellation);
            Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync(cancellation));
        }
    }

    /// <summary>The friend's backend and the player's own, as far as this page uses them.</summary>
    private sealed class FakeBackends : HttpMessageHandler
    {
        public const string Key = "the-key-of-this-launcher";
        public const string FriendProfile = """{"format":"core-profile","from":"friend"}""";
        public const string OwnProfile = """{"format":"core-profile","from":"own"}""";
        public static readonly BackendEndpoint Own = BackendEndpoint.Local(5701);

        public List<string> Sent { get; } = [];

        public List<string> Questions { get; } = [];

        public List<(string Id, string Name, bool NeedsCode)> Hosted { get; } = [];

        public string State { get; set; } = "waiting";

        public string? Kind { get; private set; }

        public string? Code { get; set; }

        public string? OwnReceived { get; private set; }

        public string? FriendReceived { get; private set; }

        /// <summary>Runs once the friend's backend has the profile, before it answers.</summary>
        public Action? OnFriendReceived { get; set; }

        /// <summary>Runs once the player's own backend has replaced the profile, before it answers.</summary>
        public Action? OnOwnReplaced { get; set; }

        public bool OwnInGame { get; set; }

        public string? RefuseOwnOnce { get; set; }

        public bool FriendIsOld { get; set; }

        public bool OwnIsOld { get; set; }

        /// <summary>The player's own backend has stopped: no connection.</summary>
        public bool OwnIsGone { get; set; }

        public int FriendVersion { get; set; } = 1;

        /// <summary>How many looks at the request get no connection.</summary>
        public int FriendLooksWithoutAnswer { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var own = request.RequestUri!.Port == Own.Port;
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var path = request.RequestUri.AbsolutePath;
            if (own && OwnIsGone)
            {
                throw new HttpRequestException("No connection could be made.");
            }

            if (path == BackendAuthClient.OAuthTokenPath)
            {
                var name = own ? "HereName" : "ThereName";
                Sent.Add($"{(own ? "own" : "friend")} sign-in {name}");
                return body.Contains($"username={name}", StringComparison.Ordinal) && body.Contains(own ? "here-secret" : "there-secret", StringComparison.Ordinal)
                    ? Json(HttpStatusCode.OK, """{"access_token":"token","expires_in":7200}""")
                    : Json(HttpStatusCode.BadRequest, """{"errorCode":"errors.com.epicgames.account.invalid_account_credentials","errorMessage":"Your e-mail and/or password are incorrect."}""");
            }

            var hosted = path.StartsWith(BackendProfileTransfer.HostPath, StringComparison.Ordinal);
            path = path[(hosted ? BackendProfileTransfer.HostPath : BackendProfileTransfer.BasePath).Length..];
            Sent.Add(request.Method == HttpMethod.Delete ? "friend DELETE" : $"{(own ? "own" : "friend")} {request.Method} {path}");
            if (own ? OwnIsOld : FriendIsOld)
            {
                return Json(HttpStatusCode.NotFound, """{"errorCode":"errors.com.epicgames.common.not_found","errorMessage":"Sorry the resource you were trying to find could not be found"}""");
            }

            if (!own && request.Method == HttpMethod.Get && path == "/requests/r1" && FriendLooksWithoutAnswer > 0)
            {
                --FriendLooksWithoutAnswer;
                throw new HttpRequestException("No connection could be made.");
            }

            if (hosted)
            {
                if (path.Length > 0)
                {
                    var id = path.Split('/')[2];
                    if (path.EndsWith("/allow", StringComparison.Ordinal) && JsonNode.Parse(body)!["code"]!.GetValue<string>() != "654321")
                    {
                        return Json(HttpStatusCode.BadRequest, """{"errorCode":"errors.com.epicgames.core.profile_transfer.code_wrong","errorMessage":"That isn't the code"}""");
                    }

                    Hosted.RemoveAll(entry => entry.Id == id);
                }

                return Json(HttpStatusCode.OK, JsonSerializer.Serialize(new { requests = Hosted.Select(entry => new { id = entry.Id, kind = "retrieve", state = "waiting", displayName = entry.Name, address = "203.0.113.5", needsCode = entry.NeedsCode, expiresAt = DateTimeOffset.UtcNow.AddMinutes(20) }) }));
            }

            // Every request on a request carries the key this launcher was given.
            Assert.Equal(path.StartsWith("/requests/", StringComparison.Ordinal), request.Headers.TryGetValues(BackendProfileTransfer.KeyHeader, out var keys) && keys.Single() == Key);
            switch (own, request.Method.Method, path)
            {
                case (_, "GET", ""):
                    return Json(HttpStatusCode.OK, $$"""{"formatVersion":{{(own ? 1 : FriendVersion)}},"maxBytes":1000,"account":"{{(own ? "HereName" : "ThereName")}}","inGame":false,"summary":{"battleRoyaleLevel":1,"saveTheWorldLevel":{{(own ? 5 : 23)}},"vbucks":100,"cosmetics":3} }""");
                case (false, "POST", "/requests"):
                    Kind = JsonNode.Parse(body)!["kind"]!.GetValue<string>();
                    return Json(HttpStatusCode.Created, JsonSerializer.Serialize(new { id = "r1", key = Key, code = Code, state = "waiting", expiresAt = DateTimeOffset.UtcNow.AddMinutes(30) }));
                case (false, "GET", "/requests/r1"):
                    return Json(HttpStatusCode.OK, JsonSerializer.Serialize(new { id = "r1", state = State, expiresAt = DateTimeOffset.UtcNow.AddMinutes(10) }));
                case (false, "DELETE", "/requests/r1"):
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                case (false, "GET", "/requests/r1/profile"):
                    return Json(HttpStatusCode.OK, FriendProfile);
                case (false, "POST", "/requests/r1/profile"):
                    FriendReceived = body;
                    OnFriendReceived?.Invoke();
                    cancellationToken.ThrowIfCancellationRequested();
                    return Json(HttpStatusCode.OK, """{"summary":{"saveTheWorldLevel":5,"vbucks":100,"cosmetics":3},"dropped":{"items":0,"files":0}}""");
                case (true, "GET", "/own/profile"):
                    return Json(HttpStatusCode.OK, OwnProfile);
                case (true, "POST", "/own/profile"):
                    if (RefuseOwnOnce is { } code)
                    {
                        RefuseOwnOnce = null;
                        return Json(HttpStatusCode.Conflict, $$"""{"errorCode":"{{code}}","errorMessage":"HereName is signed in to the game."}""");
                    }

                    OwnReceived = body;
                    OnOwnReplaced?.Invoke();
                    cancellationToken.ThrowIfCancellationRequested();
                    return Json(HttpStatusCode.OK, """{"summary":{"saveTheWorldLevel":23,"vbucks":100,"cosmetics":3},"dropped":{"items":2,"files":0}}""");
                case (true, _, "/own" or "/own/backups/b1/restore"):
                    if (request.Method == HttpMethod.Post)
                    {
                        OnOwnReplaced?.Invoke();
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    return Json(HttpStatusCode.OK, $$"""{"account":"HereName","inGame":{{(OwnInGame ? "true" : "false")}},"summary":{"battleRoyaleLevel":1,"saveTheWorldLevel":5,"vbucks":100,"cosmetics":3},"backups":[{"id":"b1","created":"2026-12-01T10:00:00Z","reason":"replaced","summary":null}]}""");
                default:
                    throw new InvalidOperationException($"{request.Method} {path}");
            }
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
