using System.Text;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher.Tests;

/// <summary>
/// The Windows Firewall rules hosting for other PCs needs (Core-Backend #538): which rules, on which profiles, whether
/// Windows already has them, and the PowerShell the one elevated step runs. Only the plans and the command text are
/// tested: nothing here reads or changes this PC's firewall or shows a UAC prompt.
/// </summary>
public sealed class HostingFirewallTests
{
    private static readonly BackendNetwork RemoteOn = BackendNetwork.Defaults with { RemoteAccess = true };

    private static FirewallInputs Own(BackendNetwork network, int servers = 4, bool hosting = true, int port = 5595, FirewallProfiles? connected = FirewallProfiles.Private) =>
        new(hosting, servers, FriendBackend: false, network, port, connected);

    private static FirewallRule Rule(FirewallPlan plan, string name) => Assert.Single(plan.Rules, rule => rule.Name == name);

    [Fact]
    public void OnlyThisPcConnecting_OpensNothing()
    {
        // Remote access off (the backend's default): the backend listens on 127.0.0.1 and drops everyone else.
        Assert.True(HostingFirewall.Plan(Own(BackendNetwork.Defaults)).IsEmpty);
    }

    [Fact]
    public void RemoteAccessOn_OpensMarvelcoCodesPortsAndTheBackend()
    {
        var plan = HostingFirewall.Plan(Own(RemoteOn));

        var game = Rule(plan, HostingFirewall.GameRuleName);
        Assert.Equal(FirewallProtocol.Udp, game.Protocol);
        Assert.Equal("7777-7800,15000-15100", game.PortsText);
        Assert.Equal("5595", Rule(plan, HostingFirewall.BackendRuleName).PortsText);
        Assert.Equal(FirewallProtocol.Tcp, Rule(plan, HostingFirewall.BackendRuleName).Protocol);
        Assert.Equal("22222", Rule(plan, HostingFirewall.QosRuleName).PortsText);
        Assert.Equal("5060,5062-5199", Rule(plan, HostingFirewall.VoiceUdpRuleName).PortsText);
        var sip = Rule(plan, HostingFirewall.VoiceTcpRuleName);
        Assert.Equal((FirewallProtocol.Tcp, "5060"), (sip.Protocol, sip.PortsText));
    }

    [Fact]
    public void VoiceOff_LeavesVoicePortsClosed()
    {
        var plan = HostingFirewall.Plan(Own(RemoteOn with { Voice = false }));
        Assert.DoesNotContain(plan.Rules, rule => rule.Name is HostingFirewall.VoiceUdpRuleName or HostingFirewall.VoiceTcpRuleName);
        Assert.Contains(plan.Rules, rule => rule.Name == HostingFirewall.BackendRuleName);
    }

    [Fact]
    public void HostingOff_StillOpensTheBackendButNotTheGameServers()
    {
        var plan = HostingFirewall.Plan(Own(RemoteOn, hosting: false));
        Assert.DoesNotContain(plan.Rules, rule => rule.Name == HostingFirewall.GameRuleName);
        Assert.Contains(plan.Rules, rule => rule.Name == HostingFirewall.BackendRuleName);
    }

    [Fact]
    public void FriendsBackend_OpensOnlyTheGameServers()
    {
        // The friend's backend, region pings and voice chat are on the friend's PC.
        var plan = HostingFirewall.Plan(new FirewallInputs(true, 2, FriendBackend: true, OwnBackend: RemoteOn, BackendPort: 5595, FirewallProfiles.Private));
        Assert.Equal(HostingFirewall.GameRuleName, Assert.Single(plan.Rules).Name);
    }

    [Fact]
    public void FriendsBackendWithoutHosting_OpensNothing()
    {
        Assert.True(HostingFirewall.Plan(new FirewallInputs(false, 2, true, null, 5595, FirewallProfiles.Private)).IsEmpty);
    }

    [Fact]
    public void ManyServers_WidenTheGameRanges()
    {
        var plan = HostingFirewall.Plan(Own(RemoteOn, servers: 60));
        Assert.Equal("7777-7896,15000-15119", Rule(plan, HostingFirewall.GameRuleName).PortsText);
    }

    [Fact]
    public void BackendSettings_DecideThePorts()
    {
        var plan = HostingFirewall.Plan(Own(RemoteOn with { QosPingPort = 0, SipPort = 6060, RtpPorts = new PortRange(7000, 7010) }, port: 40123));
        Assert.Equal("40123", Rule(plan, HostingFirewall.BackendRuleName).PortsText);
        Assert.DoesNotContain(plan.Rules, rule => rule.Name == HostingFirewall.QosRuleName);
        Assert.Equal("6060,7000-7010", Rule(plan, HostingFirewall.VoiceUdpRuleName).PortsText);
        Assert.Equal("6060", Rule(plan, HostingFirewall.VoiceTcpRuleName).PortsText);
    }

    [Fact]
    public void PrivateNetwork_CoversPrivateAndDomainOnly()
    {
        var plan = HostingFirewall.Plan(Own(RemoteOn, connected: FirewallProfiles.Private));
        Assert.Equal(FirewallProfiles.Domain | FirewallProfiles.Private, plan.Profiles);
        Assert.Equal("Domain,Private", HostingFirewall.ProfileArgument(plan.Profiles));
    }

    [Theory]
    [InlineData(FirewallProfiles.Public)]
    [InlineData(FirewallProfiles.Private | FirewallProfiles.Public)]
    public void PublicNetwork_CoversPublicToo(FirewallProfiles connected)
    {
        // Windows 10 and 11 make a new network Public, as MarvelcoCode's LAN may well have been: a Private-only rule
        // wouldn't apply there.
        var plan = HostingFirewall.Plan(Own(RemoteOn, connected: connected));
        Assert.Equal(FirewallProfiles.All, plan.Profiles);
        Assert.Equal("Any", HostingFirewall.ProfileArgument(plan.Profiles));
    }

    [Fact]
    public void UnknownNetwork_CoversEveryProfile()
    {
        Assert.Equal(FirewallProfiles.All, HostingFirewall.Plan(Own(RemoteOn, connected: null)).Profiles);
    }

    [Fact]
    public void Covers_NeedsEveryPortOnTheNeededProfiles()
    {
        var plan = HostingFirewall.Plan(new FirewallInputs(true, 2, true, null, 5595, FirewallProfiles.Private));
        var both = FirewallProfiles.Domain | FirewallProfiles.Private;

        Assert.False(HostingFirewall.Covers([], plan));
        Assert.True(HostingFirewall.Covers([new ExistingFirewallRule("Core game servers (UDP)", FirewallProtocol.Udp, "7777-7800,15000-15100", both)], plan));
        // Split over two rules, and a wider profile set, still covers.
        Assert.True(HostingFirewall.Covers([
            new ExistingFirewallRule("a", FirewallProtocol.Udp, "7777-7800", FirewallProfiles.All),
            new ExistingFirewallRule("b", FirewallProtocol.Udp, "15000-15100", both),
        ], plan));
        // A port short, the wrong protocol, a missing profile, disabled or a block rule doesn't.
        Assert.False(HostingFirewall.Covers([new ExistingFirewallRule("a", FirewallProtocol.Udp, "7777-7799,15000-15100", both)], plan));
        Assert.False(HostingFirewall.Covers([new ExistingFirewallRule("a", FirewallProtocol.Tcp, "7777-7800,15000-15100", both)], plan));
        Assert.False(HostingFirewall.Covers([new ExistingFirewallRule("a", FirewallProtocol.Udp, "7777-7800,15000-15100", FirewallProfiles.Private)], plan));
        Assert.False(HostingFirewall.Covers([new ExistingFirewallRule("a", FirewallProtocol.Udp, "7777-7800,15000-15100", both, Enabled: false)], plan));
        Assert.False(HostingFirewall.Covers([new ExistingFirewallRule("a", FirewallProtocol.Udp, "7777-7800,15000-15100", both, Allow: false)], plan));
    }

    [Fact]
    public void Covers_AskAgainWhenThePcMovesToAPublicNetwork()
    {
        var existing = new ExistingFirewallRule("a", FirewallProtocol.Udp, "7777-7800,15000-15100", FirewallProfiles.Domain | FirewallProfiles.Private);
        var onPublic = HostingFirewall.Plan(new FirewallInputs(true, 2, true, null, 5595, FirewallProfiles.Public));
        Assert.False(HostingFirewall.Covers([existing], onPublic));
    }

    [Fact]
    public void ShouldOffer_OncePerPlanWhileOnAndMissing()
    {
        var plan = HostingFirewall.Plan(Own(RemoteOn));
        var missing = new HostingFirewallStatus(plan, new FirewallState([], []), Covered: false);

        Assert.True(HostingFirewall.ShouldOffer(true, missing, null));
        Assert.False(HostingFirewall.ShouldOffer(false, missing, null));
        Assert.False(HostingFirewall.ShouldOffer(true, missing, plan.Key));
        Assert.True(HostingFirewall.ShouldOffer(true, missing, "an earlier plan"));
        Assert.False(HostingFirewall.ShouldOffer(true, missing with { Covered = true }, null));
        Assert.False(HostingFirewall.ShouldOffer(true, missing with { State = null }, null));
        Assert.False(HostingFirewall.ShouldOffer(true, new HostingFirewallStatus(FirewallPlan.None, new FirewallState([], []), true), null));
        Assert.False(HostingFirewall.ShouldOffer(true, null, null));
    }

    [Fact]
    public void AddScript_ReplacesTheGroupWithInboundAllowsForThosePortsOnly()
    {
        var script = HostingFirewall.AddScript(HostingFirewall.Plan(Own(RemoteOn with { Voice = false })));

        Assert.StartsWith("$ErrorActionPreference = 'Stop'", script, StringComparison.Ordinal);
        Assert.Contains("Remove-NetFirewallRule -Group 'Core-Launcher' -ErrorAction SilentlyContinue", script, StringComparison.Ordinal);
        Assert.Contains(
            "New-NetFirewallRule -DisplayName 'Core game servers (UDP)' -Group 'Core-Launcher' -Description 'Core-Launcher: the game servers, so players on other PCs can load into matches' -Direction Inbound -Action Allow -Protocol UDP -LocalPort '7777-7800','15000-15100' -Profile Domain,Private | Out-Null",
            script, StringComparison.Ordinal);
        Assert.Contains("-DisplayName 'Core-Backend (TCP)' -Group 'Core-Launcher'", script, StringComparison.Ordinal);
        Assert.Contains("-Protocol TCP -LocalPort '5595' -Profile Domain,Private", script, StringComparison.Ordinal);
        Assert.Contains("-Protocol UDP -LocalPort '22222' -Profile Domain,Private", script, StringComparison.Ordinal);
        Assert.Equal(3, script.Split("New-NetFirewallRule").Length - 1);
        Assert.Equal(3, script.Split("-Direction Inbound -Action Allow").Length - 1);
        // Never the firewall itself, never other rules, never outbound or every port.
        Assert.DoesNotContain("Set-NetFirewallProfile", script, StringComparison.Ordinal);
        Assert.DoesNotContain("netsh", script, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Outbound", script, StringComparison.Ordinal);
        Assert.DoesNotContain("-LocalPort Any", script, StringComparison.Ordinal);
        Assert.Contains("exit 0", script, StringComparison.Ordinal);
        Assert.Contains("exit 1", script, StringComparison.Ordinal);
    }

    [Fact]
    public void AddScript_RefusesAnEmptyPlan()
    {
        Assert.Throws<ArgumentException>(() => HostingFirewall.AddScript(FirewallPlan.None));
    }

    [Fact]
    public void RemoveScript_RemovesOnlyTheGroup()
    {
        var script = HostingFirewall.RemoveScript();
        Assert.Contains("Remove-NetFirewallRule -Group 'Core-Launcher'", script, StringComparison.Ordinal);
        Assert.DoesNotContain("New-NetFirewallRule", script, StringComparison.Ordinal);
        Assert.DoesNotContain("-DisplayName", script, StringComparison.Ordinal);
    }

    [Fact]
    public void ElevatedStartInfo_IsOneAdministratorPowerShellWithTheScriptEncoded()
    {
        const string script = "Write-Output 'it''s'";
        var info = HostingFirewall.ElevatedStartInfo(script);

        Assert.Equal("runas", info.Verb);
        Assert.True(info.UseShellExecute);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"), info.FileName);
        Assert.StartsWith("-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand ", info.Arguments, StringComparison.Ordinal);
        var encoded = info.Arguments.Split(' ')[^1];
        Assert.Equal(script, Encoding.Unicode.GetString(Convert.FromBase64String(encoded)));
    }

    [Fact]
    public void Quoting_KeepsQuotesInNamesInsideTheString()
    {
        var plan = new FirewallPlan([new FirewallRule("Core's rule", FirewallProtocol.Udp, [PortRange.One(7777)], "it's for testing")], FirewallProfiles.Private, "");
        var script = HostingFirewall.AddScript(plan);
        Assert.Contains("-DisplayName 'Core''s rule'", script, StringComparison.Ordinal);
        Assert.Contains("-Description 'Core-Launcher: it''s for testing'", script, StringComparison.Ordinal);
        Assert.Contains("-Profile Private", script, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("7777", 7777, 7777)]
    [InlineData(" 5062 - 5199 ", 5062, 5199)]
    public void PortRange_Parses(string text, int first, int last)
    {
        Assert.Equal(new PortRange(first, last), PortRange.TryParse(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("70000")]
    [InlineData("5199-5062")]
    [InlineData("RPC")]
    [InlineData("1-2-3")]
    public void PortRange_RefusesNonsense(string text)
    {
        Assert.Null(PortRange.TryParse(text));
    }

    [Fact]
    public void ParsePorts_ReadsWindowsLists()
    {
        Assert.Equal([new PortRange(7777, 7800), PortRange.One(5060)], HostingFirewall.ParsePorts("7777-7800, 5060,RPC"));
        Assert.Empty(HostingFirewall.ParsePorts(null));
    }

    [Fact]
    public void BackendNetwork_DefaultsWithoutFiles()
    {
        using var folder = new TempFolder();
        Assert.Equal(BackendNetwork.Defaults, BackendNetwork.Read(folder.Combine("data"), folder.Path));
        Assert.Equal(BackendNetwork.Defaults, BackendNetwork.Read(null, null));
    }

    [Fact]
    public void BackendNetwork_ReadsTheBackendsOwnFiles()
    {
        using var folder = new TempFolder();
        var data = folder.Combine("data");
        Directory.CreateDirectory(data);
        File.WriteAllText(folder.Combine("config.json"), """{ "remoteAccess": false, "qosPingPort": 0, "vivoxSipPort": 6060, "vivoxRtpPorts": "7000-7010" }""");
        File.WriteAllText(Path.Combine(data, "network.json"), """{ "remoteAccess": true, "publicAddress": "", "behindProxy": false }""");
        File.WriteAllText(Path.Combine(data, "settings.json"), """{ "vivoxVoice": false }""");

        var network = BackendNetwork.Read(data, folder.Path);

        // The admin panel's network.json wins over config.json, as Core-Backend's network.js reads them.
        Assert.Equal(new BackendNetwork(true, 0, false, 6060, new PortRange(7000, 7010)), network);
    }

    [Fact]
    public void BackendNetwork_IgnoresBrokenFiles()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.Combine("network.json"), "{ not json");
        File.WriteAllText(folder.Combine("config.json"), """{ "qosPingPort": 99999, "vivoxRtpPorts": "backwards" }""");
        Assert.Equal(BackendNetwork.Defaults, BackendNetwork.Read(folder.Path, folder.Path));
    }

    [Theory]
    [InlineData("[Core] Remote access is on: listening on every interface, friends can connect", true)]
    [InlineData("[Core] Remote access is off: only this PC can connect (turn it on in the admin panel to play with friends)", false)]
    [InlineData("[Network] Remote access on, public address play.example.com", true)]
    [InlineData("[Network] Remote access off", false)]
    [InlineData("Listening on port 5595", null)]
    public void BackendLines_SayRemoteAccess(string line, bool? expected)
    {
        Assert.Equal(expected, BackendHost.RemoteAccessIn(line));
    }

    [Fact]
    public void Status_SaysWhatIsNeededAndABlockRule()
    {
        var plan = HostingFirewall.Plan(new FirewallInputs(true, 2, true, null, 5595, FirewallProfiles.Private));
        var missing = new HostingFirewallStatus(plan, new FirewallState([], ["node.exe"]), false);
        Assert.Contains("Needed: UDP 7777-7800, 15000-15100", missing.Message, StringComparison.Ordinal);
        Assert.Contains("blocking node.exe", missing.Message, StringComparison.Ordinal);
        Assert.False(missing.HasRules);

        var open = new HostingFirewallStatus(plan, new FirewallState([new ExistingFirewallRule("a", FirewallProtocol.Udp, "7777-7800,15000-15100", FirewallProfiles.All)], []), true);
        Assert.StartsWith("Windows Firewall lets other PCs reach UDP 7777-7800, 15000-15100", open.Message, StringComparison.Ordinal);
        Assert.True(open.HasRules);
    }
}
