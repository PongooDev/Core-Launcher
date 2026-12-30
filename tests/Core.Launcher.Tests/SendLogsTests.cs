using System.IO.Compression;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Send logs: what is taken out of a log before it goes into the zip. Every name, address and key here is made up.</summary>
public sealed class SendLogsTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";
    private const string AesKey = "0x00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF";

    private static LogRedactor Redactor() => new(
        [("jane.doe", "[user]"), ("DESKTOP-J4N3", "[pc]"), ("JaneGamer", "[player]"), ("Bob's place", "[friend]"), ("Core", "[user]")],
        ["Hunter2Hunter2", "bobs-house.duckdns.org"]);

    [Theory]
    // Addresses. This PC's own stay, and one address keeps its number.
    [InlineData("[HTTP] 200 GET 203.0.113.7/core/api/status", "[HTTP] 200 GET [address 1]/core/api/status")]
    [InlineData("from 203.0.113.7 and 203.0.113.8, then 203.0.113.7.", "from [address 1] and [address 2], then [address 1].")]
    [InlineData("Session created by CoreServer3 at 192.168.1.20:7777", "Session created by CoreServer3 at [home address 1]:7777")]
    [InlineData("listening on 127.0.0.1:5595 and 0.0.0.0:7777", "listening on 127.0.0.1:5595 and 0.0.0.0:7777")]
    [InlineData("from 2001:db8:85a3::8a2e:370:7334 via fe80::1%12", "from [address 1] via [home address 1]")]
    [InlineData("from ::ffff:203.0.113.7", "from [address 1]")]
    [InlineData("http://[2001:db8::7]:5595/admin", "http://[address 1]:5595/admin")]
    [InlineData("on ::1 at 12:30:45", "on ::1 at 12:30:45")]
    [InlineData("Playing on x (http://bobs-house.duckdns.org:5595)", "Playing on x (http://[removed]:5595)")]
    [InlineData("Redirect: https://account-public-service-prod03.ol.epicgames.com/a -> http://play.example.org:3551/a", "Redirect: https://account-public-service-prod03.ol.epicgames.com/a -> http://[address 1]:3551/a")]
    [InlineData("connect play.example.org:5595", "connect [address 1]:5595")]
    [InlineData("getaddrinfo ENOTFOUND play.example.org", "getaddrinfo ENOTFOUND [address 1]")]
    [InlineData("peer 203-0-113-7.dsl.example.net left", "peer [address] left")]
    [InlineData("adapter 00-1A-2B-3C-4D-5E", "adapter [address]")]
    // Windows user and PC names.
    [InlineData(@"loading C:\Users\someone else\AppData\Local\Core-Launcher\Dlls\Core.dll", @"loading C:\Users\[user]\AppData\Local\Core-Launcher\Dlls\Core.dll")]
    [InlineData("merged into C:/Users/jane/AppData/x.ini", "merged into C:/Users/[user]/AppData/x.ini")]
    [InlineData("""{"path":"C:\\Users\\jane\\x"}""", """{"path":"C:\\Users\\[user]\\x"}""")]
    [InlineData("file=C%3A%5CUsers%5Cjane%5Cx", "file=C%3A%5CUsers%5C[user]%5Cx")]
    [InlineData(@"D:\Backup\jane.doe\Core.dll", @"D:\Backup\[user]\Core.dll")]
    [InlineData("CoreServer-desktop-j4n3-1 is ready", "CoreServer-[pc]-1 is ready")]
    // E-mails and names.
    [InlineData("login of jane.d+x@example.co.uk refused", "login of [e-mail] refused")]
    [InlineData("GET /core/api/presence?username=jane%40example.com&after=lobby", "GET /core/api/presence?username=[name]&after=lobby")]
    [InlineData("Client JaneGamer: started", "Client [player]: started")]
    [InlineData("-AUTH_LOGIN=\"Some Body\" -AUTH_TYPE=epic", "-AUTH_LOGIN=[name] -AUTH_TYPE=epic")]
    // Passwords, tokens and keys.
    [InlineData("-AUTH_PASSWORD=letmein99 -x", "-AUTH_PASSWORD=[removed] -x")]
    [InlineData("typed hunter2hunter2 by mistake", "typed [removed] by mistake")]
    [InlineData("""{"password":"let me in","a":1}""", """{"password":[removed],"a":1}""")]
    [InlineData("grant_type=refresh_token&refresh_token=abc123&x=1", "grant_type=refresh_token&refresh_token=[removed]&x=1")]
    [InlineData("header: Bearer 5f4dcc3b5aa765", "header: Bearer [token]")]
    [InlineData("sent eg1~eyJhbGciOiJIUzI1.eyJzdWIiOiIx.c2lnbmF0dXJl now", "sent [token] now")]
    [InlineData("key " + AesKey, "key [key]")]
    [InlineData("key ABEiM0RVZneImaq7zN3u/wARIjNEVWZ3iJmqu8zd7v8=", "key [key]")]
    [InlineData("got q7Zt2LxV9mKd4RwYb8Nc3HsPf6Gj1TeUa5", "got [key]")]
    // After an escaped character.
    [InlineData("a=%20JaneGamer%20203.0.113.7", "a=%20[player]%20[address 1]")]
    [InlineData(@"x\nJaneGamer", @"x\n[player]")]
    // Ids keep their number.
    [InlineData("profile/" + Id + "/client, " + Id, "profile/[id 1]/client, [id 1]")]
    [InlineData("SessionID=%7B68651B3C-462F-6937-1493-1BA5DA1746E6%7D", "SessionID=%7B[id 1]%7D")]
    public void WhatMustntLeaveThePcIsTakenOut(string line, string cleaned) => Assert.Equal(cleaned, Redactor().Clean(line));

    [Theory]
    [InlineData("[18:19:56.927] [Info] Finder: object globals: StaticFindObject +0x13DE630 (reference 1 of 2)")]
    [InlineData("[18:19:57.128] [Info] Hook FWebSocketsModule::CreateWebSocket: detour at 0x7FF78AB93E40")]
    [InlineData("Core Launcher v1.9.17, CoreServer2, Fortnite 14.60 (CL-14786821), node-v24.4.1-win-x64")]
    [InlineData("Updating Core-Backend main-0123456789abcdef0123456789abcdef01234567: 4 changed files")]
    [InlineData("at start (Boot.cpp:123) UClass::CreateDefaultObject is slot 0x63")]
    [InlineData("B_Prj_Athena_Arrow_Explosive_T02_PlayerPawn_Athena_C_2147482012")]
    [InlineData("https://github.com/PongooDev/CoreV2/releases/download/build-1234/Core.dll")]
    [InlineData("A password is required to log into this account.")]
    [InlineData("++Fortnite+Release-14.60-CL-14786821")]
    public void WhatHelpsStays(string line) => Assert.Equal(line, Redactor().Clean(line));

    [Fact]
    public void ANameMarkedOnceIsTakenOutOfEveryLine()
    {
        var redactor = Redactor();
        redactor.Learn(
        [
            "[HTTP] 200 GET 127.0.0.1/core/api/presence?username=Vito%20R&after=match",
            $"[XMPP] MUC join GlobalBattleRoyale as Leandro%20Games:{Id}:V2:Fortnite:WIN::{Id} ({Id}): joined (3 in)",
            "[AdminAuth] Failed login attempt: incorrect password for 'thehost' from 203.0.113.7",
            "[Core] Banned the account Bad Guy: cheating (admin panel)",
            "[Core] Refused CoreServer2's login from 203.0.113.7: no hardware ID",
        ]);

        Assert.Equal("[name]'s profile was read, [name] joined, [name] and [name] too", redactor.Clean("Vito R's profile was read, Leandro Games joined, thehost and BAD GUY too"));
        Assert.Equal("CoreServer2 is ready", redactor.Clean("CoreServer2 is ready"));
        Assert.Equal("[XMPP] MUC join GlobalBattleRoyale as [name]:[id 1]:V2:Fortnite:WIN::[id 1] ([id 1]): joined (3 in)",
            Redactor().Clean($"[XMPP] MUC join GlobalBattleRoyale as Leandro%20Games:{Id}:V2:Fortnite:WIN::{Id} ({Id}): joined (3 in)"));
    }

    [Fact]
    public void ThePlayersOfAMatchAreNumberedInTheServersLog()
    {
        var redactor = Redactor();
        redactor.Learn(
        [
            "[18:20:01.000] [Info] Battle Royale: JaneGamer is a game member in squad 3 of team 3 (1 members)",
            "[18:20:02.000] [Info] Battle Royale: Vito R7 is a game member in squad 4 of team 4 (1 members, 2 teams)",
            "[18:20:03.000] [Info] Creative: Leandro has 2 island(s) in their creative profile (0 deleted, limit 50; revision 7), last used none",
        ]);

        Assert.Equal("[18:21:00.000] [Info] Battle Royale: [name 1] eliminated [player], who comes back or had left (1 such eliminations)",
            redactor.Clean("[18:21:00.000] [Info] Battle Royale: Vito R7 eliminated JaneGamer, who comes back or had left (1 such eliminations)"));
        Assert.Equal("Player [[name 2]] killed by [name 1]", redactor.Clean("Player [Leandro] killed by vito r7"));
    }

    [Theory]
    [InlineData("Battle Royale bots: BP_PhoebeManager_C_1 names a bot Vito R7 (account id none) from PhoebeNames_NA (90 names, 12 still free)", "Vito R7")]
    [InlineData("Battle Royale bots: Vito R7's death is stored (cause 4, nobody's elimination)", "Vito R7")]
    [InlineData("Battle Royale bots: Vito R7's death is stored (cause 4, eliminated by Leandro)", "Vito R7", "Leandro")]
    [InlineData("Battle Royale bots: Vito R7's death is stored (cause 4, eliminated by Leandro, no kill feed line, respawns: still in the match)", "Vito R7", "Leandro")]
    [InlineData("Battle Royale bots: Vito R7 spots Leandro 40 m away", "Vito R7", "Leandro")]
    [InlineData("Battle Royale bots: Vito R7 is out, eliminated by Leandro (12 bots left)", "Vito R7", "Leandro")]
    [InlineData("Battle Royale bots: Vito R7 at (-120, 44, 900) walks", "Vito R7")]
    [InlineData("OnPostEarnedKill: Leandro (team 4) earned a kill; the mutators' team scores are 1 and 2 of 3", "Leandro")]
    [InlineData("VoiceChatToken: the game mode asked for Leandro's join token for squad_3: signed", "Leandro")]
    public void WhoOnlyDiesOrIsOnlyNamedIsNumberedToo(string line, params string[] names)
    {
        var redactor = Redactor();
        redactor.Learn([$"[18:20:01.000] [Info] {line}"]);

        var cleaned = redactor.Clean($"[18:20:01.000] [Info] {line}");
        Assert.All(names, name => Assert.DoesNotContain(name, cleaned));
        Assert.Contains($"[name {names.Length}]", cleaned);
    }

    [Theory]
    [InlineData("Battle Royale bots: 12 of the bot names are registered players' display names, so no bot takes them")]
    [InlineData("Battle Royale bots: 30 picks up 4 things")]
    public void ACountIsNoName(string line)
    {
        var redactor = Redactor();
        redactor.Learn([$"[18:20:01.000] [Info] {line}"]);

        Assert.Equal(line, redactor.Clean(line));
    }

    [Theory]
    [InlineData("LogFortCheats: Bring: Athena_PlayerController_C_1 brought Vito R7 (not: Leandro, )", "LogFortCheats: Bring: Athena_PlayerController_C_1 brought [names]")]
    [InlineData("LogFortCheats: Athena_PlayerController_C_1: Brought Vito R7 (not Leandro: no live pawn, the aircraft, or no room)", "LogFortCheats: Athena_PlayerController_C_1: Brought [names]")]
    public void TheBringCheatsListsAreTakenOut(string line, string cleaned) => Assert.Equal(cleaned, Redactor().Clean(line));

    [Fact]
    public void AnEliminatorWithoutANameStays()
    {
        const string Line = "[18:20:01.000] [Info] Battle Royale bots: Vito R7's death is stored (cause 4, eliminated by NPC_Pawn_Parent_C_12, no kill feed line)";
        var redactor = Redactor();
        redactor.Learn([Line]);

        Assert.Equal(Line.Replace("Vito R7", "[name 1]"), redactor.Clean(Line));
    }

    [Theory]
    [InlineData("[18:19:57.170] [Info] Core Redirect startup complete", true)]
    [InlineData("\uFEFF[18:19:56.855] [Info] Core Client starting", true)]
    [InlineData("[18:19:57.170] [Error] Exception 0xC0000005 at FortniteClient-Win64-Shipping.exe+0x123", true)]
    [InlineData("    #3 KERNEL32.DLL+0x1F2C", true)]
    [InlineData("    [rsp+D0] FortniteClient-Win64-Shipping.exe+0x1F2C", true)]
    [InlineData("[18:19:57.170] [Info] LogFortCheats: SpeedView: moves at 1.5x", true)]
    [InlineData("[18:19:57.170] [Info] LogFortOnlineAccount: signed in as somebody", false)]
    [InlineData("[18:19:57.170] [Info] LogHttp: Authorization abc", false)]
    [InlineData("[18:19:57.170] [Info] Something new: whatever", false)]
    [InlineData("free text", false)]
    public void OfTheGamesOwnLogsOnlyKnownLinesGoIn(string line, bool kept) => Assert.Equal(kept, LogBundle.KeepsGameLine(line));

    [Fact]
    public void TheZipHasTheNewestLogsAndNothingPrivate()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        Directory.CreateDirectory(paths.CoreLogs);
        var build = new BuildSettings { Name = "Fortnite 14.60", Path = folder.Combine("Fortnite"), Changelist = 14786821 };
        var binaries = Directory.CreateDirectory(Path.GetDirectoryName(build.ExecutablePath)!).FullName;
        var settings = new LauncherSettings { PlayerName = "JaneGamer", Password = "Hunter2Hunter2", Builds = [build] };
        settings.Backend.SavedRemotes = [new RemoteBackend { Name = "Bobby", Address = "bobs-house.duckdns.org:5600" }];

        var now = DateTime.UtcNow;
        void Log(string path, int minutesAgo, string text)
        {
            File.WriteAllText(path, text);
            File.SetLastWriteTimeUtc(path, now.AddMinutes(-minutesAgo));
        }

        var dirty = $"JaneGamer Hunter2Hunter2 bobs-house.duckdns.org Bobby 203.0.113.7 a@example.com {Id} {AesKey} C:\\Users\\jane\\x {Environment.UserName}";
        Log(Path.Combine(paths.Logs, "Launcher.log"), 0, $"[10:00:00.000] {dirty}\r\nlast line");
        Log(Path.Combine(paths.Logs, "Backend.log"), 0, dirty);
        Log(Path.Combine(paths.Logs, "Backend.previous.log"), 60, dirty);
        Log(Path.Combine(paths.CoreLogs, "Server_log_100.txt"), 300, "too old");
        Log(Path.Combine(paths.CoreLogs, "Server_log_200.txt"), 30, dirty);
        Log(Path.Combine(paths.CoreLogs, "Redirect_log_200.txt"), 30, $"[10:00:00.000] [Info] Redirect: https://x.epicgames.com/a?token=abc&username=JaneGamer -> http://203.0.113.7:5595/a?token=abc\r\n{dirty}");
        // Still running: next to the exe.
        Log(Path.Combine(binaries, "Server_log_300.txt"), 1, "[10:00:00.000] [Info] Server ready");
        Log(Path.Combine(binaries, "Client_log_400.txt"), 1, $"[10:00:00.000] [Info] Core Client starting\r\n[10:00:01.000] [Info] LogOnline: {dirty}");

        var result = SupportLogs.Write(paths, settings, [], $"Data folder: {dirty}", folder.Combine("Downloads"), TestContext.Current.CancellationToken);

        Assert.StartsWith("Core-logs-", Path.GetFileName(result.Path));
        Assert.Equal(["Launcher.log", "Backend.log", "Backend.previous.log", "Server_log_300.txt", "Server_log_200.txt", "Redirect_log_200.txt", "Client_log_400.txt"], result.Logs);
        using var zip = ZipFile.OpenRead(result.Path);
        var texts = zip.Entries.ToDictionary(entry => entry.Name, entry =>
        {
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        });
        Assert.Equal(["about.txt", .. result.Logs], texts.Keys);
        Assert.All(texts, text =>
        {
            foreach (var secret in new[] { "JaneGamer", "Hunter2", "bobs-house", "Bobby", "203.0.113", "example.com", Id, AesKey, "jane", "token=" })
            {
                Assert.DoesNotContain(secret, text.Value, StringComparison.OrdinalIgnoreCase);
            }
        });
        Assert.Contains("last line", texts["Launcher.log"]);
        Assert.Contains("Redirect: https://x.epicgames.com/a -> http://[address 1]:5595/a", texts["Redirect_log_200.txt"]);
        Assert.Contains("[1 lines of other kinds were left out]", texts["Client_log_400.txt"]);
        Assert.Empty(Directory.GetFiles(folder.Combine("Downloads"), "*.tmp"));

        // A second one in the same minute doesn't replace the first.
        Assert.NotEqual(result.Path, SupportLogs.Write(paths, settings, [], "", folder.Combine("Downloads"), TestContext.Current.CancellationToken).Path);
    }

    [Fact]
    public void ALongLogKeepsItsStartAndItsEnd()
    {
        using var folder = new TempFolder();
        var log = folder.Combine("Server_log_1.txt");
        var line = "[10:00:00.000] [Info] a line in the middle\n";
        File.WriteAllText(log, "first line\n" + string.Concat(Enumerable.Repeat(line, (LogBundle.KeptStart + LogBundle.KeptEnd) / line.Length + 5000)) + "last line");

        var zip = LogBundle.Write([new BundledLog("Server_log_1.txt", log, false)], new LogRedactor([], []), "", folder.Path, DateTime.Now, TestContext.Current.CancellationToken);
        using var archive = ZipFile.OpenRead(zip.Path);
        using var reader = new StreamReader(archive.GetEntry("Server_log_1.txt")!.Open());
        var lines = reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        Assert.Equal("first line", lines[0]);
        Assert.Equal("last line", lines[^1]);
        Assert.Single(lines, text => text.EndsWith("MB in the middle were left out]", StringComparison.Ordinal));
        Assert.All(lines[1..^1].Where(text => !text.Contains("left out")), text => Assert.Equal(line.TrimEnd(), text));
    }
}
