using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.Json;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Discord;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Discord Rich Presence (CoreV2 #467): the IPC frames, the activity's words, the backend's presence and when the pipe is written.</summary>
public sealed class DiscordPresenceTests
{
    private static readonly DateTimeOffset GameStarted = new(2026, 11, 16, 20, 0, 0, TimeSpan.Zero);

    private static readonly DiscordActivity InLobby = PresenceText.Activity(new PresenceFacts(PresenceStage.Lobby, "6.30", GameStarted));

    [Fact]
    public void AFrameIsTheOpcodeAndPayloadLengthLittleEndianThenTheUtf8Json()
    {
        var frame = DiscordIpc.Encode(DiscordOpcode.Frame, """{"state":"Größe"}""");

        Assert.Equal(1, BinaryPrimitives.ReadInt32LittleEndian(frame));
        var payload = Encoding.UTF8.GetBytes("""{"state":"Größe"}""");
        Assert.Equal(payload.Length, BinaryPrimitives.ReadInt32LittleEndian(frame.AsSpan(4)));
        Assert.Equal(DiscordIpc.HeaderSize + payload.Length, frame.Length);
        Assert.Equal(payload, frame[DiscordIpc.HeaderSize..]);
        Assert.Equal((DiscordOpcode.Frame, payload.Length), DiscordIpc.ReadHeader(frame));
    }

    [Fact]
    public async Task FramesReadBackOneAtATimeAndAClosedPipeReadsNull()
    {
        var stream = new MemoryStream([.. DiscordIpc.Encode(DiscordOpcode.Ping, "{}"), .. DiscordIpc.Encode(DiscordOpcode.Frame, """{"evt":"READY"}""")]);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Equal((DiscordOpcode.Ping, "{}"), await DiscordIpc.ReadAsync(stream, cancellation));
        Assert.Equal((DiscordOpcode.Frame, """{"evt":"READY"}"""), await DiscordIpc.ReadAsync(stream, cancellation));
        Assert.Null(await DiscordIpc.ReadAsync(stream, cancellation));

        var cut = DiscordIpc.Encode(DiscordOpcode.Frame, """{"evt":"READY"}""")[..12];
        Assert.Null(await DiscordIpc.ReadAsync(new MemoryStream(cut), cancellation));
    }

    [Fact]
    public void ALengthOutOfRangeIsRefused()
    {
        var header = new byte[DiscordIpc.HeaderSize];
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), DiscordIpc.MaxPayload + 1);
        Assert.Throws<InvalidDataException>(() => DiscordIpc.ReadHeader(header));

        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), -1);
        Assert.Throws<InvalidDataException>(() => DiscordIpc.ReadHeader(header));
    }

    [Fact]
    public void TheHandshakeIsVersionOneWithTheApplicationId()
    {
        Assert.Equal("""{"v":1,"client_id":"1234567890"}""", DiscordIpc.Handshake("1234567890"));
    }

    [Fact]
    public void SetActivityCarriesTheLinesTheTimerInMillisecondsAndTheImage()
    {
        using var json = JsonDocument.Parse(DiscordIpc.SetActivity(4242, InLobby, "nonce-1"));
        var root = json.RootElement;

        Assert.Equal("SET_ACTIVITY", root.GetProperty("cmd").GetString());
        Assert.Equal("nonce-1", root.GetProperty("nonce").GetString());
        var arguments = root.GetProperty("args");
        Assert.Equal(4242, arguments.GetProperty("pid").GetInt32());
        var activity = arguments.GetProperty("activity");
        Assert.Equal("Fortnite 6.30, Season 6", activity.GetProperty("details").GetString());
        Assert.Equal("In the lobby", activity.GetProperty("state").GetString());
        Assert.Equal(GameStarted.ToUnixTimeMilliseconds(), activity.GetProperty("timestamps").GetProperty("start").GetInt64());
        Assert.Equal("core_logo", activity.GetProperty("assets").GetProperty("large_image").GetString());
        Assert.Equal("Core", activity.GetProperty("assets").GetProperty("large_text").GetString());
        Assert.False(activity.GetProperty("instance").GetBoolean());
    }

    [Fact]
    public void ClearingSendsSetActivityWithoutAnActivity()
    {
        using var json = JsonDocument.Parse(DiscordIpc.SetActivity(4242, null, "nonce-2"));
        var arguments = json.RootElement.GetProperty("args");

        Assert.Equal("SET_ACTIVITY", json.RootElement.GetProperty("cmd").GetString());
        Assert.Equal(4242, arguments.GetProperty("pid").GetInt32());
        Assert.False(arguments.TryGetProperty("activity", out _));
    }

    [Fact]
    public void NoBuildAndNoGameLeaveOutTheDetailsAndTheTimer()
    {
        using var json = JsonDocument.Parse(DiscordIpc.SetActivity(1, PresenceText.Activity(new PresenceFacts(PresenceStage.Launcher)), "n"));
        var activity = json.RootElement.GetProperty("args").GetProperty("activity");

        Assert.False(activity.TryGetProperty("details", out _));
        Assert.False(activity.TryGetProperty("timestamps", out _));
        Assert.Equal("In the launcher", activity.GetProperty("state").GetString());
        Assert.Equal("Core", activity.GetProperty("assets").GetProperty("large_text").GetString());
    }

    [Fact]
    public void TextIsKeptWithinDiscordsLimits()
    {
        Assert.Null(DiscordIpc.Text(null));
        Assert.Null(DiscordIpc.Text(" a "));
        Assert.Equal("ab", DiscordIpc.Text(" ab "));
        var clipped = DiscordIpc.Text(new string('x', 200))!;
        Assert.Equal(DiscordIpc.MaxText, clipped.Length);
        Assert.EndsWith("…", clipped);
        Assert.Equal(new string('y', DiscordIpc.MaxText), DiscordIpc.Text(new string('y', DiscordIpc.MaxText)));
    }

    [Fact]
    public void DiscordsAnswersAreReadForReadyErrorsAndCloseReasons()
    {
        Assert.True(DiscordIpc.IsReady("""{"cmd":"DISPATCH","data":{"v":1},"evt":"READY","nonce":null}"""));
        Assert.False(DiscordIpc.IsReady("""{"cmd":"SET_ACTIVITY","evt":null,"nonce":"1"}"""));
        Assert.False(DiscordIpc.IsReady("not json"));

        Assert.Null(DiscordIpc.Error("""{"cmd":"SET_ACTIVITY","data":{},"evt":null,"nonce":"1"}"""));
        Assert.Equal("child \"state\" fails", DiscordIpc.Error("""{"cmd":"SET_ACTIVITY","data":{"code":4000,"message":"child \"state\" fails"},"evt":"ERROR","nonce":"1"}"""));

        Assert.Equal("Invalid Client ID (4000)", DiscordIpc.CloseReason("""{"code":4000,"message":"Invalid Client ID"}"""));
        Assert.Equal("no reason given", DiscordIpc.CloseReason(""));
    }

    [Fact]
    public void TheLinesSayTheBuildTheSeasonAndWhatIsGoingOn()
    {
        static (string?, string) Lines(PresenceFacts facts) => PresenceText.Activity(facts) is var activity ? (activity.Details, activity.State) : default;

        Assert.Equal(("In the launcher", "Fortnite 14.60, Chapter 2 Season 4"), Lines(new(PresenceStage.Launcher, "14.60")));
        Assert.Equal(("In the launcher", "Hosting 2 servers, 14 players"), Lines(new(PresenceStage.Launcher, "14.60", Servers: 2, Players: 14)));
        Assert.Equal(("Fortnite 14.60, Chapter 2 Season 4", "Starting the game"), Lines(new(PresenceStage.Starting, "14.60", GameStarted)));
        Assert.Equal(("Fortnite 6.30, Season 6", "In the lobby"), Lines(new(PresenceStage.Lobby, "6.30", GameStarted)));
        Assert.Equal(("Fortnite 6.30, Season 6", "In a match, Battle Royale"), Lines(new(PresenceStage.Match, "6.30", GameStarted, MatchMode.BattleRoyale)));
        Assert.Equal(("Fortnite 6.30", "In a match, Save the World"), Lines(new(PresenceStage.Match, "6.30", GameStarted, MatchMode.SaveTheWorld)));
        Assert.Equal(("Fortnite", "In the game"), Lines(new(PresenceStage.Playing, null, GameStarted)));
        Assert.Equal("Hosting 1 server, 1 player", PresenceText.Activity(new(PresenceStage.Lobby, "6.30", GameStarted, Servers: 1, Players: 1)).LargeText);
        Assert.Equal("Hosting 1 server", PresenceText.Hosting(1, null));
        Assert.Null(PresenceText.Hosting(0, 5));
    }

    [Fact]
    public void TheStageIsStartingOnlyUntilTheGameLoggedIn()
    {
        Assert.Equal(PresenceStage.Starting, PresenceText.Stage(PlayerActivity.Unknown, backendCanSay: true, wasOnline: false));
        Assert.Equal(PresenceStage.Starting, PresenceText.Stage(PlayerActivity.Offline, true, false));
        Assert.Equal(PresenceStage.Lobby, PresenceText.Stage(PlayerActivity.Lobby, true, true));
        Assert.Equal(PresenceStage.Match, PresenceText.Stage(PlayerActivity.Match, true, true));
        Assert.Equal(PresenceStage.Playing, PresenceText.Stage(PlayerActivity.Offline, true, true));
        Assert.Equal(PresenceStage.Playing, PresenceText.Stage(PlayerActivity.Unknown, false, false));
    }

    [Theory]
    [InlineData("1.1", null)]
    [InlineData("1.7.2", null)]
    [InlineData("1.8", "Season 1")]
    [InlineData("1.10", "Season 1")]
    [InlineData("1.11", "Season 2")]
    [InlineData("2.5", "Season 2")]
    [InlineData("3.0", "Season 3")]
    [InlineData("10.40", "Season X")]
    [InlineData("11.00", "Chapter 2 Season 1")]
    [InlineData("15.20", "Chapter 2 Season 5")]
    [InlineData("15.21", "Chapter 2 Season 5")]
    [InlineData("15.30", "Chapter 2 Season 5")]
    [InlineData("15.50", "Chapter 2 Season 5")]
    [InlineData("16.00", "Chapter 2 Season 6")]
    [InlineData("16.10", "Chapter 2 Season 6")]
    [InlineData("16.20", "Chapter 2 Season 6")]
    [InlineData("16.30", "Chapter 2 Season 6")]
    [InlineData("16.40", "Chapter 2 Season 6")]
    [InlineData("19.10", "Chapter 3 Season 1")]
    [InlineData("Cert", null)]
    public void TheSeasonComesFromTheVersion(string version, string? season) => Assert.Equal(season, PresenceText.Season(version));

    [Theory]
    [InlineData("203.0.113.7")]
    [InlineData("14.60.1.2")]
    [InlineData("MrPodge6")]
    [InlineData("14.60 podge@example.com")]
    public void AVersionThatIsntPlainNumbersIsLeftOut(string version)
    {
        var activity = PresenceText.Activity(new PresenceFacts(PresenceStage.Lobby, version, GameStarted));
        Assert.Equal("Fortnite", activity.Details);
        Assert.DoesNotContain(version, DiscordIpc.SetActivity(1, activity, "n"));
    }

    [Fact]
    public async Task TheStatusNeverHoldsTheNameTheAddressOrTheServersNames()
    {
        using var folder = new TempFolder();
        await using var host = new LauncherHost(new LauncherPaths(folder.Combine("Launcher")));
        var settings = SettingsStore.Clone(host.Settings);
        settings.PlayerName = "SecretPlayer";
        settings.Password = "SecretPassword1";
        settings.Backend.UseRemote = true;
        settings.Backend.Remote.Name = "SecretFriend";
        settings.Backend.Remote.Address = "203.0.113.7:5595";
        settings.Builds = [new BuildSettings { Name = "SecretBuildName", Path = folder.Path, Changelist = KnownBuilds.Fortnite630 }];
        settings.SelectedBuild = "SecretBuildName";
        host.SaveSettings(settings);

        var discord = new FakeDiscord();
        var presence = discord.Presence();
        await using (var rich = new RichPresence(host, presence, new HttpClient()))
        {
            rich.Start();
            await discord.SentAsync(1);
            await presence.Idle;
        }

        var sent = Assert.Single(discord.Connections).Sent;
        Assert.Equal("Fortnite 6.30, Season 6", Activity(sent[0])!.Value.GetProperty("state").GetString());
        Assert.Null(Activity(sent[^1]));
        Assert.All(sent, json =>
        {
            Assert.DoesNotContain("Secret", json);
            Assert.DoesNotContain("203.0.113", json);
            Assert.DoesNotContain(Environment.UserName, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Environment.MachineName, json, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void OnlyUploadedPicturesAreSent()
    {
        var facts = new PresenceFacts(PresenceStage.Match, "6.30", GameStarted);
        Assert.Equal((DiscordArt.Logo, null), (PresenceText.Activity(facts, new HashSet<string>()).LargeImage, PresenceText.Activity(facts, new HashSet<string>()).SmallImage));
        Assert.Equal("state_corey", PresenceText.Activity(facts, new HashSet<string> { "state_corey" }).SmallImage);
        var withArt = PresenceText.Activity(facts, new HashSet<string> { "state_corey", "state_match" });
        Assert.Equal("state_match", withArt.SmallImage);

        using var json = JsonDocument.Parse(DiscordIpc.SetActivity(1, withArt, "n"));
        var assets = json.RootElement.GetProperty("args").GetProperty("activity").GetProperty("assets");
        Assert.Equal("core_logo", assets.GetProperty("large_image").GetString());
        Assert.Equal("state_match", assets.GetProperty("small_image").GetString());
        Assert.Equal("In a match", assets.GetProperty("small_text").GetString());
    }

    [Fact]
    public void TheModeIsNamedOnlyWhenItIsCertain()
    {
        static ListedSession On(string mode, int players, string owner = "CoreServer1") => new(owner, mode, new SessionPlayers(players, 100));
        static ServerAssignment? Nobodys(string login) => null;
        static ServerAssignment? Party(string login) => login == "CoreServer3" ? new ServerAssignment("b", true, KnownBuilds.PartyRoyale) : null;

        Assert.Equal("Battle Royale", MatchMode.Of([On("FORTATHENA", 3), On("FORTPVE", 0)], Nobodys, false));
        Assert.Equal("Save the World", MatchMode.Of([On("FORTPVE", 1), On("FORTOUTPOST", 1)], Nobodys, false));
        Assert.Null(MatchMode.Of([On("FORTATHENA", 3), On("FORTPVE", 1)], Nobodys, false));
        Assert.Null(MatchMode.Of([On("FORTATHENA", 3)], Nobodys, creativeInside: true));
        Assert.Equal("Party Royale", MatchMode.Of([On("FORTATHENA", 3, "CoreServer3")], Party, true));
        Assert.Null(MatchMode.Of([On("SOMETHING", 3)], Nobodys, false));
        Assert.Null(MatchMode.Of([], Nobodys, false));
    }

    [Fact]
    public async Task OverDiscordsLimitTheLatestActivityGoesOutOnceThereIsRoom()
    {
        var discord = new FakeDiscord { Window = TimeSpan.FromMilliseconds(600) };
        await using var presence = discord.Presence();
        for (var count = 1; count <= DiscordPresence.MaxUpdates; ++count)
        {
            presence.Show(InLobby with { State = $"State {count}" });
            await presence.Idle;
        }

        presence.Show(InLobby with { State = "Skipped" });
        presence.Show(InLobby with { State = "Latest" });
        Assert.Equal(DiscordPresence.MaxUpdates, discord.States.Count);
        await presence.Idle;
        Assert.Equal(["State 5", "Latest"], discord.States[^2..]);
        Assert.Equal(DiscordPresence.MaxUpdates + 1, discord.States.Count);
    }

    [Fact]
    public async Task TurningItOffDoesntWaitForDiscordsLimit()
    {
        var discord = new FakeDiscord { Window = TimeSpan.FromMinutes(10) };
        await using var presence = discord.Presence();
        for (var count = 1; count <= DiscordPresence.MaxUpdates; ++count)
        {
            presence.Show(InLobby with { State = $"State {count}" });
            await presence.Idle;
        }

        presence.Show(InLobby with { State = "Waits" });
        presence.Show(null);
        await presence.Idle.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var connection = Assert.Single(discord.Connections);
        Assert.Null(Activity(connection.Sent[^1]));
        Assert.True(connection.Disposed);
    }

    [Fact]
    public async Task ReconnectShowsTheSameActivityOnceDiscordRunsAgain()
    {
        var discord = new FakeDiscord { Running = false };
        await using var presence = discord.Presence();
        presence.Reconnect();
        presence.Show(InLobby);
        await presence.Idle;
        presence.Reconnect();
        await presence.Idle;
        Assert.Equal(2, discord.Opens);

        discord.Running = true;
        presence.Reconnect();
        await presence.Idle;
        presence.Reconnect();
        await presence.Idle;
        Assert.Equal(["In the lobby"], discord.States);

        // Discord was restarted.
        discord.Connections[0].Connected = false;
        presence.Reconnect();
        await presence.Idle;
        Assert.Equal(["In the lobby", "In the lobby"], discord.States);
        Assert.Equal(4, discord.Opens);
    }

    [Fact]
    public void TheVersionIsTheOnePlayersCallTheBuild()
    {
        Assert.Equal("6.30", KnownBuilds.VersionOf(KnownBuilds.Fortnite630));
        Assert.Equal("1.1", KnownBuilds.VersionOf(KnownBuilds.Cert));
        Assert.Null(KnownBuilds.VersionOf(1));

        using var folder = new TempFolder();
        Directory.CreateDirectory(folder.Combine("Engine", "Build"));
        File.WriteAllText(folder.Combine("Engine", "Build", "Build.version"), """{"MajorVersion":4,"MinorVersion":26,"PatchVersion":0,"Changelist":14786821,"BranchName":"++Fortnite+Release-14.60"}""");
        Assert.Equal("14.60", RichPresence.VersionOf(new BuildSettings { Path = folder.Path, Changelist = 14786821 }));
        Assert.Equal("6.30", RichPresence.VersionOf(new BuildSettings { Path = folder.Path, Changelist = KnownBuilds.Fortnite630 }));
        Assert.Null(RichPresence.VersionOf(new BuildSettings { Path = folder.Combine("missing"), Changelist = 1 }));
    }

    [Fact]
    public void ItIsOnByDefaultAlsoForSettingsSavedBeforeIt()
    {
        Assert.True(new LauncherSettings().DiscordRichPresence);

        using var folder = new TempFolder();
        File.WriteAllText(folder.Combine("settings.json"), """{"Version":3,"SetupComplete":true,"PlayerName":"MrPodge6"}""");
        Assert.True(new SettingsStore(folder.Combine("settings.json")).Load().DiscordRichPresence);

        File.WriteAllText(folder.Combine("settings.json"), """{"Version":3,"DiscordRichPresence":false}""");
        Assert.False(new SettingsStore(folder.Combine("settings.json")).Load().DiscordRichPresence);
    }

    [Fact]
    public void BackendPresenceAsksForTheLoginAndTheStateItLastSaw()
    {
        var backend = BackendEndpoint.Local(5595);
        Assert.Equal("http://127.0.0.1:5595/core/api/presence?username=Mr%20Podge", BackendPresence.Url(backend, " Mr Podge ", PlayerActivity.Unknown));
        Assert.Equal("http://127.0.0.1:5595/core/api/presence?username=podge%40example.com&after=lobby", BackendPresence.Url(backend, "podge@example.com", PlayerActivity.Lobby));
        Assert.EndsWith("&after=match", BackendPresence.Url(backend, "a", PlayerActivity.Match));
        Assert.EndsWith("&after=offline", BackendPresence.Url(backend, "a", PlayerActivity.Offline));
    }

    [Theory]
    [InlineData("""{"displayName":"MrPodge6","state":"lobby"}""", PlayerActivity.Lobby, "MrPodge6")]
    [InlineData("""{"displayName":"MrPodge6","state":"match"}""", PlayerActivity.Match, "MrPodge6")]
    [InlineData("""{"state":"offline"}""", PlayerActivity.Offline, null)]
    [InlineData("""{"displayName":" ","state":"offline"}""", PlayerActivity.Offline, null)]
    public void BackendPresenceReadsTheStateAndName(string json, PlayerActivity activity, string? name)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Equal(new PlayerPresence(activity, name), BackendPresence.Parse(document.RootElement));
    }

    [Theory]
    [InlineData("""{"state":"dancing"}""")]
    [InlineData("""{"displayName":"MrPodge6"}""")]
    [InlineData("""[]""")]
    public void BackendPresenceSkipsAnythingElse(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Null(BackendPresence.Parse(document.RootElement));
    }

    [Fact]
    public async Task ABackendWithoutTheRouteIsNotServedAndOneThatFailsIsAskedAgain()
    {
        var backend = BackendEndpoint.Local(5595);
        var cancellation = TestContext.Current.CancellationToken;
        HttpStatusCode status = HttpStatusCode.NotFound;
        string body = "";
        using var http = new HttpClient(new Answer(() => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") }));

        Assert.True((await BackendPresence.ReadAsync(http, backend, "MrPodge6", PlayerActivity.Unknown, cancellation)).Unsupported);

        status = HttpStatusCode.Forbidden;
        Assert.True((await BackendPresence.ReadAsync(http, backend, "MrPodge6", PlayerActivity.Unknown, cancellation)).Unsupported);

        (status, body) = (HttpStatusCode.OK, "<html>not Core</html>");
        Assert.True((await BackendPresence.ReadAsync(http, backend, "MrPodge6", PlayerActivity.Unknown, cancellation)).Unsupported);

        status = HttpStatusCode.ServiceUnavailable;
        var failed = await BackendPresence.ReadAsync(http, backend, "MrPodge6", PlayerActivity.Unknown, cancellation);
        Assert.False(failed.Unsupported);
        Assert.Null(failed.Presence);

        (status, body) = (HttpStatusCode.OK, """{"displayName":"MrPodge6","state":"match"}""");
        Assert.Equal(new PlayerPresence(PlayerActivity.Match, "MrPodge6"), (await BackendPresence.ReadAsync(http, backend, "MrPodge6", PlayerActivity.Lobby, cancellation)).Presence);

        using var down = new HttpClient(new Answer(() => throw new HttpRequestException("refused")));
        Assert.Same(PresenceRead.Failed, await BackendPresence.ReadAsync(down, backend, "MrPodge6", PlayerActivity.Unknown, cancellation));
    }

    [Fact]
    public async Task WithoutAnApplicationIdNothingTouchesDiscord()
    {
        var discord = new FakeDiscord();
        await using var presence = discord.Presence("");

        presence.Show(InLobby);
        await presence.Idle;

        Assert.False(presence.Enabled);
        Assert.Equal(0, discord.Opens);
    }

    [Fact]
    public async Task AnActivityIsSentOnceAndOnlyAChangeIsSentAgain()
    {
        var discord = new FakeDiscord();
        await using var presence = discord.Presence();

        presence.Show(InLobby);
        await presence.Idle;
        presence.Show(InLobby with { });
        await presence.Idle;
        Assert.Equal(1, discord.Opens);
        Assert.Equal(["In the lobby"], discord.States);

        presence.Show(InLobby with { State = PresenceText.InMatch });
        await presence.Idle;
        Assert.Equal(1, discord.Opens);
        Assert.Equal(["In the lobby", "In a match"], discord.States);
    }

    [Fact]
    public async Task EveryActivityHasBothButtons()
    {
        Assert.All(DiscordPresence.Buttons, button => Assert.InRange(button.Label.Length, 1, 32));
        var discord = new FakeDiscord();
        await using var presence = discord.Presence();

        foreach (var state in new[] { PresenceText.InLauncher, "In the lobby", PresenceText.InMatch })
        {
            presence.Show(InLobby with { State = state });
            await presence.Idle;
        }

        var sent = Assert.Single(discord.Connections).Sent;
        Assert.Equal(3, sent.Count);
        Assert.All(sent, json =>
        {
            Assert.Equal([("Join the Discord", "https://discord.gg/coreuni"), ("Get Core", "https://github.com/PongooDev/Core-Launcher/releases/latest")],
                Activity(json)!.Value.GetProperty("buttons").EnumerateArray().Select(button => (button.GetProperty("label").GetString()!, button.GetProperty("url").GetString()!)));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnActivityRefusedWithTheButtonIsSentOnceMoreWithoutIt(bool duringTheSend)
    {
        var discord = new FakeDiscord { RefuseDuringTheSend = duringTheSend };
        await using var presence = discord.Presence();

        presence.Show(InLobby);
        await presence.Idle;
        var connection = Assert.Single(discord.Connections);
        if (!duringTheSend)
        {
            connection.Refuse(connection.Sent[0]);
            await presence.Idle;
        }

        Assert.Equal(["In the lobby", "In the lobby"], discord.States);
        Assert.True(HasButton(connection.Sent[0]));
        Assert.False(HasButton(connection.Sent[1]));

        // Refused without it too: it isn't the button, and there is nothing else to try.
        connection.Refuse(connection.Sent[1]);
        await presence.Idle;
        Assert.Equal(2, connection.Sent.Count);

        connection.RefuseDuringTheSend = false;
        presence.Show(InLobby with { State = PresenceText.InMatch });
        await presence.Idle;
        Assert.True(HasButton(connection.Sent[2]));

        // A late answer to an earlier activity changes nothing.
        connection.Refuse(connection.Sent[0]);
        await presence.Idle;
        Assert.Equal(3, connection.Sent.Count);
    }

    private static bool HasButton(string json) => Activity(json)!.Value.TryGetProperty("buttons", out _);

    [Fact]
    public async Task WhileDiscordIsntRunningItTriesAgainOnlyWithTheNextChange()
    {
        var discord = new FakeDiscord { Running = false };
        await using var presence = discord.Presence();

        presence.Show(InLobby);
        await presence.Idle;
        presence.Show(InLobby);
        await presence.Idle;
        Assert.Equal(1, discord.Opens);
        Assert.Empty(discord.States);

        discord.Running = true;
        presence.Show(InLobby with { State = PresenceText.InMatch });
        await presence.Idle;
        Assert.Equal(2, discord.Opens);
        Assert.Equal(["In a match"], discord.States);
    }

    [Fact]
    public async Task APipeDiscordClosedIsReopenedForTheNextChange()
    {
        var discord = new FakeDiscord();
        await using var presence = discord.Presence();

        presence.Show(InLobby);
        await presence.Idle;
        discord.Connections[0].Connected = false;

        presence.Show(InLobby with { State = PresenceText.InMatch });
        await presence.Idle;

        Assert.Equal(2, discord.Opens);
        Assert.True(discord.Connections[0].Disposed);
        Assert.Equal(["In the lobby", "In a match"], discord.States);
    }

    [Fact]
    public async Task AWriteThatFailsDropsThePipeAndTheNextChangeReopensIt()
    {
        var discord = new FakeDiscord();
        await using var presence = discord.Presence();

        presence.Show(InLobby);
        await presence.Idle;
        discord.Connections[0].Fail = true;
        presence.Show(InLobby with { State = PresenceText.InMatch });
        await presence.Idle;
        Assert.True(discord.Connections[0].Disposed);

        presence.Show(InLobby with { State = PresenceText.InLauncher });
        await presence.Idle;
        Assert.Equal(2, discord.Opens);
        Assert.Equal(["In the lobby", "In the launcher"], discord.States);
    }

    [Fact]
    public async Task TurningItOffClearsTheActivityAndLetsGoOfThePipe()
    {
        var discord = new FakeDiscord();
        await using var presence = discord.Presence();

        presence.Show(InLobby);
        await presence.Idle;
        presence.Show(null);
        await presence.Idle;

        var connection = Assert.Single(discord.Connections);
        Assert.Equal(2, connection.Sent.Count);
        Assert.Null(Activity(connection.Sent[1]));
        Assert.True(connection.Disposed);

        presence.Show(null);
        await presence.Idle;
        Assert.Equal(1, discord.Opens);
    }

    [Fact]
    public async Task ClosingTheLauncherClearsTheActivity()
    {
        var discord = new FakeDiscord();
        var presence = discord.Presence();

        presence.Show(InLobby);
        await presence.Idle;
        await presence.DisposeAsync();

        var connection = Assert.Single(discord.Connections);
        Assert.Null(Activity(connection.Sent[^1]));
        Assert.True(connection.Disposed);
        presence.Show(InLobby with { State = PresenceText.InMatch });
        Assert.Single(discord.Connections);
    }

    [Fact]
    public void BackendRetriesDoubleUpToAMinute()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), RichPresence.Retry(1));
        Assert.Equal(TimeSpan.FromSeconds(10), RichPresence.Retry(2));
        Assert.Equal(TimeSpan.FromSeconds(40), RichPresence.Retry(4));
        Assert.Equal(TimeSpan.FromSeconds(60), RichPresence.Retry(5));
        Assert.Equal(TimeSpan.FromSeconds(60), RichPresence.Retry(100));
    }

    /// <summary>The activity a SET_ACTIVITY frame carries; null for a clear.</summary>
    private static JsonElement? Activity(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("args").TryGetProperty("activity", out var activity) ? activity.Clone() : null;
    }

    private sealed class FakeDiscord
    {
        public bool Running { get; set; } = true;

        /// <summary>Refuses each activity with a button before its send returns.</summary>
        public bool RefuseDuringTheSend { get; init; }

        public TimeSpan? Window { get; init; }

        public int Opens { get; private set; }

        public async Task SentAsync(int count)
        {
            for (var tries = 0; tries < 200 && Connections.Sum(connection => connection.Sent.Count) < count; ++tries)
            {
                await Task.Delay(25);
            }
        }

        public List<FakeConnection> Connections { get; } = [];

        /// <summary>The state line of every activity sent, over all connections.</summary>
        public List<string> States => [.. Connections.SelectMany(connection => connection.Sent).Select(Activity).OfType<JsonElement>().Select(activity => activity.GetProperty("state").GetString()!)];

        public DiscordPresence Presence(string applicationId = "1234567890") => new(applicationId, 4242, _ => { }, _ =>
        {
            ++Opens;
            if (!Running)
            {
                return Task.FromResult<IDiscordConnection?>(null);
            }

            var connection = new FakeConnection { RefuseDuringTheSend = RefuseDuringTheSend };
            Connections.Add(connection);
            return Task.FromResult<IDiscordConnection?>(connection);
        }, Window);
    }

    private sealed class FakeConnection : IDiscordConnection
    {
        public bool Connected { get; set; } = true;

        public event Action<string?>? Refused;

        public bool RefuseDuringTheSend { get; set; }

        public void Refuse(string json) => Refused?.Invoke(DiscordIpc.Nonce(json));

        public bool Fail { get; set; }

        public bool Disposed { get; private set; }

        public List<string> Sent { get; } = [];

        public Task SendAsync(DiscordOpcode opcode, string json, CancellationToken cancellation)
        {
            Assert.Equal(DiscordOpcode.Frame, opcode);
            if (Fail || !Connected)
            {
                Connected = false;
                throw new IOException("The Discord pipe closed");
            }

            Sent.Add(json);
            if (RefuseDuringTheSend && Activity(json) is not null && HasButton(json))
            {
                Refuse(json);
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Connected = false;
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Answer(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond());
    }
}
