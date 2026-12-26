using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

public sealed class BuildSupportTests
{
    [Theory]
    [InlineData(KnownBuilds.Fortnite1340, "", true)] // Core-Backend #585: a Battle Royale only copy
    [InlineData(KnownBuilds.Fortnite1340, "pakchunk11-WindowsClient.sig", true)]
    [InlineData(KnownBuilds.Fortnite1340, "pakchunk110-WindowsClient.pak", true)]
    [InlineData(KnownBuilds.Fortnite1340, "pakchunk11-WindowsClient.pak", false)]
    [InlineData(KnownBuilds.Fortnite1430, "pakchunk11_s1-WindowsClient.pak", true)] // one shared 14.30: the chunk's first pak is missing
    [InlineData(KnownBuilds.Fortnite1300, "", true)]
    [InlineData(KnownBuilds.Fortnite1261, "", false)] // older builds aren't checked
    public void ACopyWithoutSaveTheWorldIsTold(int changelist, string pak, bool lacks)
    {
        using var folder = new TempFolder();
        var build = new BuildSettings { Name = "Fortnite", Path = folder.Path, Changelist = changelist };
        Assert.False(KnownBuilds.LacksSaveTheWorld(build)); // no Paks folder: nothing to say about it

        var paks = Directory.CreateDirectory(ServerAssets.PaksFolder(folder.Path)).FullName;
        foreach (var name in new[] { "pakchunk0-WindowsClient.pak", "pakchunk10-WindowsClient.pak", pak }.Where(name => name.Length > 0))
        {
            File.WriteAllBytes(Path.Combine(paks, name), WholePak());
        }

        Assert.Equal(lacks, KnownBuilds.LacksSaveTheWorld(build));
        Assert.Contains("complete copy", KnownBuilds.SaveTheWorldMissing(build), StringComparison.Ordinal);

        // Only for a server that hosts Save the World.
        var settings = new LauncherSettings { Builds = [build], SelectedBuild = build.Name };
        settings.Servers.BattleRoyaleInstances = 2;
        settings.Servers.Instances = 1;
        Assert.Equal(lacks, ServerPlan.SaveTheWorldWarning(settings) is not null);
        settings.Servers.Instances = 0;
        Assert.Null(ServerPlan.SaveTheWorldWarning(settings));
    }

    /// <summary>A made-up pak: its content, then version 11's footer, whose magic is 204 bytes before the end.</summary>
    private static byte[] WholePak()
    {
        var pak = new byte[5000];
        BitConverter.TryWriteBytes(pak.AsSpan(pak.Length - 204), 0x5A6F12E1u);
        BitConverter.TryWriteBytes(pak.AsSpan(pak.Length - 200), 11);
        return pak;
    }

    [Theory]
    [InlineData(5000, false)]
    [InlineData(4000, true)] // another shared 14.30: the pak stops early
    [InlineData(100, true)]
    [InlineData(0, true)]
    public void ASaveTheWorldPakThatIsCutShortIsTold(int length, bool lacks)
    {
        using var folder = new TempFolder();
        var build = new BuildSettings { Name = "Fortnite", Path = folder.Path, Changelist = KnownBuilds.Fortnite1430 };
        var paks = Directory.CreateDirectory(ServerAssets.PaksFolder(folder.Path)).FullName;
        File.WriteAllBytes(Path.Combine(paks, "pakchunk11_s1-WindowsClient.pak"), WholePak());
        var pak = Path.Combine(paks, "pakchunk11-WindowsClient.pak");
        File.WriteAllBytes(pak, WholePak()[..length]);

        Assert.Equal(lacks, KnownBuilds.LacksSaveTheWorld(build));

        // One that can't be read is no reason for a warning.
        using var locked = new FileStream(pak, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.False(KnownBuilds.LacksSaveTheWorld(build));
    }

    [Theory]
    [InlineData(true, true, 5000, false)]
    [InlineData(true, true, 4999, true)] // the content stops early
    [InlineData(true, false, 0, true)]
    [InlineData(false, true, 5000, true)]
    [InlineData(false, false, 0, true)] // the pak alone has nothing in it
    public void From1440OnSaveTheWorldIsInTheContainerBesideThePak(bool toc, bool content, int length, bool lacks)
    {
        using var folder = new TempFolder();
        var build = new BuildSettings { Name = "Fortnite", Path = folder.Path, Changelist = KnownBuilds.Fortnite1440 };
        var paks = Directory.CreateDirectory(ServerAssets.PaksFolder(folder.Path)).FullName;
        File.WriteAllBytes(Path.Combine(paks, "pakchunk11-WindowsClient.pak"), WholePak());
        if (toc)
        {
            File.WriteAllBytes(Path.Combine(paks, "pakchunk11-WindowsClient.utoc"), BuildCheckTests.Contents(5000));
        }

        if (content)
        {
            File.WriteAllBytes(Path.Combine(paks, "pakchunk11-WindowsClient.ucas"), new byte[length]);
        }

        Assert.Equal(lacks, KnownBuilds.LacksSaveTheWorld(build));
        Assert.Contains(".utoc", KnownBuilds.SaveTheWorldMissing(build));
    }

    private static readonly BuildVersion Fortnite11 = new(4, 16, 0, KnownBuilds.Cert, "++Fortnite+Release-Cert");
    private static readonly BuildVersion Fortnite12 = new(4, 16, 0, KnownBuilds.Fortnite12, "++Fortnite+Release-Cert");
    private static readonly BuildVersion Unsupported = new(4, 20, 0, 3968866, "++Fortnite+Release-3.4");

    private const string ClientArguments = "-epicapp=Fortnite -epicenv=Prod -epicportal -SkipPatchCheck";
    private const string ServerArguments = ClientArguments + " -nullrhi -nosplash -nosound";

    private static string Json(BuildSettings build) => JsonSerializer.Serialize(build);

    [Fact]
    public void EachKnownBuildHasItsSupportLevel()
    {
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Cert));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(3541083));
        Assert.Equal(BuildSupport.Unsupported, KnownBuilds.SupportOf(3968866));
        Assert.Equal(BuildSupport.Unsupported, KnownBuilds.SupportOf(0));
        Assert.True(KnownBuilds.IsKnown(3541083));
        Assert.Equal("Fortnite 1.1 (Cert CL-3532353)", KnownBuilds.Create(@"F:\Builds\1.1", Fortnite11, allowUnsupported: false).Name);
        Assert.Equal("Fortnite 1.2 (CL-3541083)", KnownBuilds.Create(@"F:\Builds\1.2", Fortnite12, allowUnsupported: false).Name);
    }

    [Fact]
    public void Fortnite12GetsTheSameLaunchSettingsAs11()
    {
        var cert = KnownBuilds.Create(@"F:\Builds\1.1", Fortnite11, allowUnsupported: false);
        var build = KnownBuilds.Create(@"F:\Builds\1.2.0\Fortnite\Fortnite", Fortnite12, allowUnsupported: false);

        Assert.Equal(3541083, build.Changelist);
        Assert.Equal(@"F:\Builds\1.2.0\Fortnite\Fortnite", build.Path);
        Assert.Equal(@"F:\Builds\1.2.0\Fortnite\Fortnite\FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe", build.ExecutablePath);
        Assert.Equal(cert.Executable, build.Executable);
        Assert.Equal(ClientArguments, build.ClientArguments);
        Assert.Equal(ServerArguments + " -McpRegion=NA", build.ServerArguments);
        Assert.Equal(cert.ClientArguments, build.ClientArguments);
        Assert.Equal(cert.ServerArguments, build.ServerArguments);
        Assert.True(build.UseHttpProxy);
        Assert.Equal([DllRole.Redirect, DllRole.Client], build.ClientDlls);
        Assert.Equal([DllRole.Redirect, DllRole.Server], build.ServerDlls);
        Assert.False(build.CoreDefaultsAdded);
        Assert.Equal(Json(build), Json(KnownBuilds.Create(@"F:\Builds\1.2.0\Fortnite\Fortnite", Fortnite12, allowUnsupported: true)));
    }

    [Fact]
    public void Fortnite12PlaysAndHostsWithTheUnsupportedSwitchOff()
    {
        var build = KnownBuilds.Create(@"F:\Builds\1.2", Fortnite12, allowUnsupported: false);
        var before = Json(build);
        var settings = new LauncherSettings { Builds = [build] };

        Assert.False(settings.AllowUnsupportedBuilds);
        Assert.True(KnownBuilds.CanPlay(build));
        Assert.True(KnownBuilds.CanHost(build));
        Assert.Empty(KnownBuilds.SetAllowUnsupported(settings, true));
        Assert.Empty(KnownBuilds.SetAllowUnsupported(settings, false));
        Assert.Equal(before, Json(build));

        build.ServerDlls = [DllRole.Redirect];
        Assert.False(KnownBuilds.CanHost(build));
        Assert.Equal("Fortnite 1.2 (CL-3541083) has the Core DLLs turned off (Settings → Builds)", KnownBuilds.NotSupported(build, allowUnsupported: false));
    }

    [Fact]
    public void MessagesGiveTheSupportedBuildsAsRangesOfVersions()
    {
        Assert.Equal("Fortnite 1.1 to 14.00 and 14.20", KnownBuilds.SupportedNames);
        Assert.Equal("Fortnite 14.10 and 14.30 to 14.50", KnownBuilds.InProgressNames);
        Assert.Equal("Fortnite 1.1 to 14.00 and 14.20, and support for Fortnite 14.10 and 14.30 to 14.50 is in progress", KnownBuilds.SupportSummary);

        var other = KnownBuilds.Create(@"F:\Builds\Other", Unsupported, allowUnsupported: false);
        Assert.Equal(
            "Core doesn't support Fortnite 3.4 CL-3968866 yet. It supports Fortnite 1.1 to 14.00 and 14.20, and support for Fortnite 14.10 and 14.30 to 14.50 is in progress. Turn on Allow unsupported builds in Settings → Builds to try it.",
            KnownBuilds.NotSupported(other, allowUnsupported: false));
        Assert.Equal(
            "Fortnite 3.4 CL-3968866 isn't supported and may not work: Core is only tested on Fortnite 1.1 to 14.00 and 14.20, and support for Fortnite 14.10 and 14.30 to 14.50 is in progress.",
            KnownBuilds.UnsupportedWarning(other.Name));
    }

    [Fact]
    public void OnlyBuildsCoreDoesNotFullySupportGetALogWarning()
    {
        var cert = KnownBuilds.Create(@"F:\Builds\1.1", Fortnite11, allowUnsupported: false);
        var fortnite12 = KnownBuilds.Create(@"F:\Builds\1.2", Fortnite12, allowUnsupported: false);
        fortnite12.Name = "1.2";
        var other = KnownBuilds.Create(@"F:\Builds\Other", Unsupported, allowUnsupported: true);

        Assert.Null(KnownBuilds.SupportWarning(cert));
        Assert.Null(KnownBuilds.SupportWarning(fortnite12));
        Assert.Equal(KnownBuilds.UnsupportedWarning("Fortnite 3.4 CL-3968866"), KnownBuilds.SupportWarning(other));
        Assert.Equal("support in progress, some things may not work yet", KnownBuilds.InProgressNote);
    }

    [Fact]
    public async Task A12BuildPlaysWithTheSwitchOffAndItsLogHasNoSupportNote()
    {
        using var folder = new TempFolder();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var host = new LauncherHost(new LauncherPaths(folder.Combine("Launcher")));
        try
        {
            var settings = SettingsStore.Clone(host.Settings);
            settings.PlayerName = "Tester";
            settings.Servers.Enabled = false;
            settings.Backend.Source = BackendSource.External;
            settings.Backend.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            // cmd.exe stands in for the game; "&rem" swallows the switches the launcher appends.
            settings.Builds.Add(new BuildSettings
            {
                Name = "1.2",
                Path = Environment.SystemDirectory,
                Executable = "cmd.exe",
                Changelist = KnownBuilds.Fortnite12,
                ClientArguments = "/c ping -n 60 127.0.0.1 >nul &rem",
                UseHttpProxy = true,
            });
            host.SaveSettings(settings);
            Assert.False(host.Settings.AllowUnsupportedBuilds);

            await host.PlayAsync();

            var log = host.ClientLog("Tester").Snapshot();
            Assert.StartsWith("(launcher) --- ", log[0]);
            Assert.DoesNotContain(log, line => line.Contains("Core's support for", StringComparison.Ordinal));
            Assert.DoesNotContain(log, line => line.Contains("isn't supported", StringComparison.Ordinal));

            var client = host.ClientFor("Tester")!;
            host.StopClient("Tester");
            await client.Game.Finished.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            await host.DisposeAsync();
            listener.Stop();
        }
    }

    [Fact]
    public void A12BuildAddedWithTheUnsupportedSwitchBecomesTheKnownBuild()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("settings.json");
        File.WriteAllText(path, $$"""
            {
              "Version": 2,
              "SelectedBuild": "fortnite cert CL-3541083",
              "AllowUnsupportedBuilds": true,
              "Builds": [
                { "Name": "Cert CL-3532353", "Path": "F:\\Builds\\1.1", "Changelist": 3532353, "UseHttpProxy": true,
                  "ClientArguments": "{{ClientArguments}}", "ServerArguments": "{{ServerArguments}} -McpRegion=NA",
                  "ClientDlls": [ "Redirect", "Client" ], "ServerDlls": [ "Redirect", "Server" ] },
                { "Name": "Fortnite Cert CL-3541083", "Path": "F:\\Builds\\1.2.0\\Fortnite\\Fortnite", "Changelist": 3541083, "UseHttpProxy": true,
                  "ClientArguments": "{{ClientArguments}} -log", "ServerArguments": "{{ServerArguments}} -McpRegion=NA",
                  "ClientDlls": [ "Redirect", "Client" ], "ServerDlls": [ "Redirect", "Server" ], "CoreDefaultsAdded": true },
                { "Name": "Fortnite 3.4 CL-3968866", "Path": "F:\\Builds\\1.8", "Changelist": 3968866, "UseHttpProxy": true,
                  "ClientArguments": "{{ClientArguments}}", "ServerArguments": "{{ServerArguments}} -McpRegion=NA",
                  "ClientDlls": [ "Redirect", "Client" ], "ServerDlls": [ "Redirect", "Server" ], "CoreDefaultsAdded": true }
              ]
            }
            """);
        var store = new SettingsStore(path);

        var settings = store.Load();
        var build = settings.Builds[1];

        Assert.Equal(SettingsStore.CurrentVersion, JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("Version").GetInt32());
        Assert.Equal("Fortnite 1.1 (Cert CL-3532353)", settings.Builds[0].Name);
        Assert.Equal("Fortnite 1.2 (CL-3541083)", build.Name);
        Assert.Equal("Fortnite 1.2 (CL-3541083)", settings.SelectedBuild);
        Assert.Same(build, settings.FindSelectedBuild());
        Assert.Equal(@"F:\Builds\1.2.0\Fortnite\Fortnite", build.Path);
        Assert.Equal(ClientArguments + " -log", build.ClientArguments);
        Assert.Equal(ServerArguments + " -McpRegion=NA", build.ServerArguments);
        Assert.False(build.CoreDefaultsAdded);
        Assert.True(settings.Builds[2].CoreDefaultsAdded);
        Assert.Equal("Fortnite 3.4 CL-3968866", settings.Builds[2].Name);

        var before = Json(build);
        Assert.Equal([settings.Builds[2]], KnownBuilds.SetAllowUnsupported(settings, false));
        Assert.Equal(before, Json(build));
        Assert.True(KnownBuilds.CanPlay(build));
        Assert.True(KnownBuilds.CanHost(build));
        Assert.False(KnownBuilds.CanPlay(settings.Builds[2]));

        // Migrated once: a name given by hand afterwards stays, even one that looks made up.
        build.Name = "Fortnite Cert CL-3541083";
        settings.SelectedBuild = build.Name;
        store.Save(settings);
        var reloaded = store.Load();
        Assert.Equal("Fortnite Cert CL-3541083", reloaded.Builds[1].Name);
        Assert.False(reloaded.AllowUnsupportedBuilds);
        Assert.True(KnownBuilds.CanHost(reloaded.Builds[1]));
    }

    [Fact]
    public void Earlier12BuildsKeepTheirOwnNamesAndOptions()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("settings.json");
        File.WriteAllText(path, $$"""
            {
              "Version": 2,
              "SelectedBuild": "1.2",
              "Builds": [
                { "Name": "1.1", "Path": "F:\\Builds\\1.1", "Changelist": 3532353, "UseHttpProxy": true,
                  "ClientArguments": "{{ClientArguments}}", "ServerArguments": "{{ServerArguments}} -McpRegion=NA",
                  "ClientDlls": [ "Redirect", "Client" ], "ServerDlls": [ "Redirect", "Server" ] },
                { "Name": "1.2", "Path": "F:\\Builds\\1.2.0\\Fortnite\\Fortnite", "Changelist": 3541083, "UseHttpProxy": true,
                  "ClientArguments": "{{ClientArguments}}", "ServerArguments": "{{ServerArguments}}",
                  "ClientDlls": [ "Redirect", "Client" ], "ServerDlls": [ "Redirect", "Server" ] },
                { "Name": "Fortnite Cert CL-3541083", "Path": "F:\\Builds\\Off", "Changelist": 3541083,
                  "ClientArguments": "{{ClientArguments}}", "ServerArguments": "{{ServerArguments}} -mcpregion=EU" },
                { "Name": "Fortnite Cert CL-3541083 (2)", "Path": "F:\\Builds\\Copy", "Changelist": 3541083,
                  "ClientArguments": "{{ClientArguments}}", "ServerArguments": "{{ServerArguments}}" }
              ]
            }
            """);

        var settings = new SettingsStore(path).Load();
        var (handNamed, addedOff, copy) = (settings.Builds[1], settings.Builds[2], settings.Builds[3]);

        Assert.Equal(["1.1", "1.2", "Fortnite 1.2 (CL-3541083)", "Fortnite 1.2 (CL-3541083) (2)"], settings.Builds.Select(build => build.Name));
        Assert.Equal("1.2", settings.SelectedBuild);

        // Core's options turned on by hand: kept, and the servers get the region the known build has.
        Assert.Equal(ClientArguments, handNamed.ClientArguments);
        Assert.Equal(ServerArguments + " -McpRegion=NA", handNamed.ServerArguments);
        Assert.Equal([DllRole.Redirect, DllRole.Client], handNamed.ClientDlls);

        // Added with the switch off (every Core option off): Core's options, keeping the region set by hand.
        foreach (var build in new[] { addedOff, copy })
        {
            Assert.True(build.UseHttpProxy);
            Assert.Equal([DllRole.Redirect, DllRole.Client], build.ClientDlls);
            Assert.Equal([DllRole.Redirect, DllRole.Server], build.ServerDlls);
            Assert.False(build.CoreDefaultsAdded);
            Assert.True(KnownBuilds.CanPlay(build));
            Assert.True(KnownBuilds.CanHost(build));
        }

        Assert.Equal(ServerArguments + " -mcpregion=EU", addedOff.ServerArguments);
        Assert.Equal(ServerArguments + " -McpRegion=NA", copy.ServerArguments);
        Assert.Equal(@"F:\Builds\Copy", copy.Path);
    }

    [Fact]
    public void A1420BuildThatV191AddedAsUnsupportedBecomesTheKnownBuild()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("settings.json");
        File.WriteAllText(path, $$"""
            {
              "Version": 4,
              "SelectedBuild": "Fortnite 14.20 CL-14354056",
              "Builds": [
                { "Name": "Fortnite 14.20 CL-14354056", "Path": "F:\\Builds\\14.20", "Changelist": 14354056,
                  "ClientArguments": "{{ClientArguments}}", "ServerArguments": "{{ServerArguments}}" },
                { "Name": "Mine", "Path": "F:\\Builds\\Mine", "Changelist": 14354056, "UseHttpProxy": true, "CoreDefaultsAdded": true,
                  "ClientArguments": "{{ClientArguments}} -log", "ServerArguments": "{{ServerArguments}} -McpRegion=EU",
                  "ClientDlls": [ "Redirect" ], "ServerDlls": [ "Redirect", "Server" ] },
                { "Name": "Fortnite 14.60 CL-14786821", "Path": "F:\\Builds\\14.60", "Changelist": 14786821 },
                { "Name": "Fortnite Cert CL-3541083", "Path": "F:\\Builds\\1.2", "Changelist": 3541083 }
              ]
            }
            """);

        var settings = new SettingsStore(path).Load();

        var added = settings.Builds[0];
        Assert.Equal("Fortnite 14.20 (CL-14354056)", added.Name);
        Assert.Same(added, settings.FindSelectedBuild());
        Assert.Equal(@"F:\Builds\14.20", added.Path);
        Assert.True(added.UseHttpProxy);
        Assert.Equal([DllRole.Redirect, DllRole.Client], added.ClientDlls);
        Assert.Equal([DllRole.Redirect, DllRole.Server], added.ServerDlls);
        Assert.True(KnownBuilds.CanPlay(added));
        Assert.True(KnownBuilds.CanHost(added));

        var mine = settings.Builds[1];
        Assert.Equal("Mine", mine.Name);
        Assert.False(mine.CoreDefaultsAdded);
        Assert.Equal([DllRole.Redirect], mine.ClientDlls);
        Assert.Equal(ServerArguments + " -McpRegion=EU", mine.ServerArguments);

        // The others stay as they were: one Core doesn't know, and a name given by hand after version 3.
        Assert.True(KnownBuilds.HasCoreOff(settings.Builds[2]));
        Assert.Equal("Fortnite Cert CL-3541083", settings.Builds[3].Name);
    }

    [Theory]
    [InlineData("Cert CL-3532353", 3532353, "Fortnite 1.1 (Cert CL-3532353)")]
    [InlineData("Cert CL-3532353 (3)", 3532353, "Fortnite 1.1 (Cert CL-3532353) (3)")]
    [InlineData("Fortnite Cert CL-3541083", 3541083, "Fortnite 1.2 (CL-3541083)")]
    [InlineData("Fortnite CL-3541083", 3541083, "Fortnite 1.2 (CL-3541083)")]
    [InlineData("Fortnite 1.2.0 CL-3541083 (2)", 3541083, "Fortnite 1.2 (CL-3541083) (2)")]
    [InlineData("Fortnite 1.2 (CL-3541083)", 3541083, null)]
    [InlineData("1.2", 3541083, null)]
    [InlineData("My Cert CL-3541083", 3541083, null)]
    [InlineData("Fortnite Cert CL-3541083", 3532353, null)]
    [InlineData("Fortnite 3.4 CL-3968866", 3968866, null)]
    public void OnlyNamesTheLauncherMadeUpAreRenamed(string name, int changelist, string? renamed)
    {
        Assert.Equal(renamed, KnownBuilds.CurrentName(name, changelist));
    }
}
