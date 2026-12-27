using System.Text;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Processes;

namespace Core.Launcher.Tests;

public sealed class PurchaseFlowConfigTests
{
    private const string LocalUrl = "http:///127.0.0.1:5595/purchase";

    [Fact]
    public void The_url_is_the_backends_host_after_a_triple_slash()
    {
        Assert.Equal(LocalUrl, PurchaseFlowConfig.Url(BackendEndpoint.Local(5595)));
        Assert.Equal("http:///my-house.duckdns.org:5600/purchase", PurchaseFlowConfig.Url(new BackendEndpoint("my-house.duckdns.org", 5600)));
        Assert.Equal("http:///[2001:db8::1]:5595/purchase", PurchaseFlowConfig.Url(new BackendEndpoint("2001:db8::1", 5595)));
        Assert.Equal("https:///core.example.com/purchase", PurchaseFlowConfig.Url(new BackendEndpoint("core.example.com", 443, Secure: true)));
        Assert.Equal("https:///core.example.com:8443/purchase", PurchaseFlowConfig.Url(new BackendEndpoint("core.example.com", 8443, Secure: true)));
    }

    [Fact]
    public void The_ini_is_the_builds_noredist_default_game_ini()
    {
        Assert.Equal(@"E:\3.5.2\Fortnite\FortniteGame\Config\NoRedist\DefaultGame.ini", PurchaseFlowConfig.GameIniPath(@"E:\3.5.2\Fortnite"));
    }

    [Fact]
    public void Creates_the_folder_and_file()
    {
        using var folder = new TempFolder();
        var ini = folder.Combine("Saved", "Config", "WindowsClient", "Game.ini");

        Assert.True(PurchaseFlowConfig.Write(ini, LocalUrl));
        Assert.Equal($"[EpicPurchaseFlow]\r\nProd=\"{LocalUrl}\"\r\n!ProdAltDomains=ClearArray\r\nbUsePaymentWeb=false\r\n", File.ReadAllText(ini));
        Assert.False(PurchaseFlowConfig.Write(ini, LocalUrl));
    }

    [Fact]
    public void Adds_the_section_after_the_files_others()
    {
        var existing = "[/Script/FortniteGame.FortGameUserSettings]\r\nbShowFPS=True\r\n\r\n[Paths]\r\nFoo=Bar\r\n";

        Assert.Equal(existing + $"\r\n[EpicPurchaseFlow]\r\nProd=\"{LocalUrl}\"\r\n!ProdAltDomains=ClearArray\r\nbUsePaymentWeb=false\r\n", PurchaseFlowConfig.Merge(existing, LocalUrl));
        Assert.Equal($"[A]\nB=1\n\n[EpicPurchaseFlow]\nProd=\"{LocalUrl}\"\n!ProdAltDomains=ClearArray\nbUsePaymentWeb=false\n", PurchaseFlowConfig.Merge("[A]\nB=1\n", LocalUrl));
        Assert.Equal($"[A]\r\nB=1\r\n\r\n[EpicPurchaseFlow]\r\nProd=\"{LocalUrl}\"\r\n!ProdAltDomains=ClearArray\r\nbUsePaymentWeb=false\r\n", PurchaseFlowConfig.Merge("[A]\r\nB=1", LocalUrl));
    }

    [Fact]
    public void Replaces_only_the_old_prod_line()
    {
        var existing = "[A]\r\nProd=keep\r\n\r\n[EpicPurchaseFlow]\r\nGamedev=gd\r\nProd=https://launcher-website-prod07.ol.epicgames.com/purchase\r\nStage=st\r\nprod=repeat\r\n\r\n[B]\r\nC=1\r\n";

        Assert.Equal(
            $"[A]\r\nProd=keep\r\n\r\n[EpicPurchaseFlow]\r\nGamedev=gd\r\nProd=\"{LocalUrl}\"\r\nStage=st\r\n!ProdAltDomains=ClearArray\r\nbUsePaymentWeb=false\r\n\r\n[B]\r\nC=1\r\n",
            PurchaseFlowConfig.Merge(existing, LocalUrl));
    }

    [Fact]
    public void Adds_prod_to_a_section_without_it()
    {
        Assert.Equal($"[EpicPurchaseFlow]\r\nStage=st\r\nProd=\"{LocalUrl}\"\r\n!ProdAltDomains=ClearArray\r\nbUsePaymentWeb=false\r\n\r\n[B]\r\nC=1\r\n",
            PurchaseFlowConfig.Merge("[EpicPurchaseFlow]\r\nStage=st\r\n\r\n[B]\r\nC=1\r\n", LocalUrl));
    }

    [Fact]
    public void Keeps_the_files_encoding_and_points_at_an_https_backend()
    {
        using var folder = new TempFolder();
        var ini = folder.Combine("Game.ini");
        File.WriteAllText(ini, "[EpicPurchaseFlow]\nProd=old\n\n[A]\nName=Ünïcode\n", Encoding.Unicode);
        var url = PurchaseFlowConfig.Url(new BackendEndpoint("core.example.com", 443, Secure: true));

        Assert.True(PurchaseFlowConfig.Write(ini, url));

        var bytes = File.ReadAllBytes(ini);
        Assert.Equal([0xFF, 0xFE], bytes[..2]);
        Assert.Equal("[EpicPurchaseFlow]\nProd=\"https:///core.example.com/purchase\"\n!ProdAltDomains=ClearArray\nbUsePaymentWeb=false\n\n[A]\nName=Ünïcode\n", File.ReadAllText(ini));
    }

    // Core-Backend #346: from 6.02 the pak's [EpicPurchaseFlow] has ProdAltDomains, which hung 6.20's purchase flow after
    // the page's cookie (the triple slash leaves GetUrlDomain no domain to swap). The NoRedist file clears them, and a file
    // written before (Prod only) gets the line on the next launch.
    [Fact]
    public void Clears_the_alt_domains_once_and_adds_the_line_to_an_older_file()
    {
        using var folder = new TempFolder();
        var ini = folder.Combine("NoRedist", "DefaultGame.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
        File.WriteAllText(ini, $"[EpicPurchaseFlow]\r\nProd={LocalUrl}\r\n");

        Assert.True(PurchaseFlowConfig.Write(ini, LocalUrl));
        Assert.Equal($"[EpicPurchaseFlow]\r\nProd=\"{LocalUrl}\"\r\n!ProdAltDomains=ClearArray\r\nbUsePaymentWeb=false\r\n", File.ReadAllText(ini));
        Assert.False(PurchaseFlowConfig.Write(ini, LocalUrl));

        // Repeats of the clear line go, as repeats of Prod do.
        Assert.Equal($"[EpicPurchaseFlow]\r\nProd=\"{LocalUrl}\"\r\n!ProdAltDomains=ClearArray\r\nbUsePaymentWeb=false\r\n",
            PurchaseFlowConfig.Merge("[EpicPurchaseFlow]\r\nProd=old\r\n!ProdAltDomains=Clear\r\n!prodaltdomains=Clear\r\n", LocalUrl));
    }

    [Fact]
    public void The_sign_on_is_the_backends_in_the_builds_noredist_default_engine_ini()
    {
        Assert.Equal(@"E:\3.5.2\Fortnite\FortniteGame\Config\NoRedist\DefaultEngine.ini", PurchaseFlowConfig.EngineIniPath(@"E:\3.5.2\Fortnite"));
        Assert.Equal([("Protocol", "http"), ("RedirectUrl", "127.0.0.1:5595")], PurchaseFlowConfig.IdentityEntries(BackendEndpoint.Local(5595)));
        Assert.Equal([("Protocol", "http"), ("RedirectUrl", "[2001:db8::1]:5595")], PurchaseFlowConfig.IdentityEntries(new BackendEndpoint("2001:db8::1", 5595)));
        Assert.Equal([("Protocol", "https"), ("RedirectUrl", "core.example.com")], PurchaseFlowConfig.IdentityEntries(new BackendEndpoint("core.example.com", 443, Secure: true)));
    }

    [Fact]
    public void Writes_the_identity_section_keeping_its_other_keys()
    {
        using var folder = new TempFolder();
        var ini = folder.Combine("NoRedist", "DefaultEngine.ini");
        var entries = PurchaseFlowConfig.IdentityEntries(BackendEndpoint.Local(5595));

        Assert.True(PurchaseFlowConfig.Write(ini, PurchaseFlowConfig.IdentitySection, entries));
        Assert.Equal("[OnlineSubsystemMcp.OnlineIdentityMcp]\r\nProtocol=http\r\nRedirectUrl=127.0.0.1:5595\r\n", File.ReadAllText(ini));
        Assert.False(PurchaseFlowConfig.Write(ini, PurchaseFlowConfig.IdentitySection, entries));

        var existing = "[OnlineSubsystemMcp.OnlineIdentityMcp]\r\nDomain=keep\r\nProtocol=https\r\nRedirectUrl=accounts.epicgames.com\r\n\r\n[B]\r\nC=1\r\n";
        Assert.Equal("[OnlineSubsystemMcp.OnlineIdentityMcp]\r\nDomain=keep\r\nProtocol=http\r\nRedirectUrl=127.0.0.1:5595\r\n\r\n[B]\r\nC=1\r\n",
            PurchaseFlowConfig.Merge(existing, PurchaseFlowConfig.IdentitySection, entries));
    }

    [Theory]
    [InlineData(4573279, true)]
    [InlineData(4629139, false)]
    [InlineData(4667333, false)]
    public void Protocol_is_written_only_before_7_00(int changelist, bool keeps)
    {
        var entries = PurchaseFlowConfig.IdentityEntries(BackendEndpoint.Local(5595), changelist);
        var removals = PurchaseFlowConfig.IdentityRemovals(changelist);
        Assert.Equal(keeps, entries.Any(entry => entry.Key == "Protocol"));
        Assert.Contains(("RedirectUrl", "127.0.0.1:5595"), entries);

        using var folder = new TempFolder();
        var ini = folder.Combine("NoRedist", "DefaultEngine.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
        File.WriteAllText(ini, "[OnlineSubsystemMcp.OnlineIdentityMcp]\r\nProtocol=http\r\nRedirectUrl=127.0.0.1:5595\r\n\r\n[B]\r\nProtocol=keep\r\n");

        Assert.Equal(!keeps, PurchaseFlowConfig.Write(ini, PurchaseFlowConfig.IdentitySection, entries, removals));
        var text = File.ReadAllText(ini);
        Assert.Equal(keeps, text.Contains("Protocol=http"));
        Assert.Contains("Protocol=keep", text);
        Assert.Contains("RedirectUrl=127.0.0.1:5595", text);
        Assert.Equal(keeps, PurchaseFlowConfig.Merge("", PurchaseFlowConfig.IdentitySection, entries, removals).Contains("Protocol="));
    }

    [Theory]
    [InlineData(4573279, "http")]
    [InlineData(4629139, "https")]
    [InlineData(4667333, "https")]
    [InlineData(4727874, "https")]
    [InlineData(0, "http")]
    public void The_sign_in_opens_over_https_from_7_00_whatever_the_backends_scheme(int changelist, string scheme)
    {
        Assert.Equal(scheme, PurchaseFlowConfig.SignInScheme(BackendEndpoint.Local(5595), changelist));
        Assert.Equal("https", PurchaseFlowConfig.SignInScheme(new BackendEndpoint("core.example.com", 443, Secure: true), changelist));
    }
}
