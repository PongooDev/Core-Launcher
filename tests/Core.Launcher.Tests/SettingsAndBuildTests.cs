using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

public sealed class SettingsAndBuildTests
{
    private const string CertBuildVersion = """
        {
        	"MajorVersion" : 4,
        	"MinorVersion" : 16,
        	"PatchVersion" : 0,
        	"Changelist" : 3532353,
        	"CompatibleChangelist" : 0,
        	"IsLicenseeVersion" : 0,
        	"IsPromotedBuild" : 1,
        	"BranchName" : "++Fortnite+Release-Cert"
        }
        """;

    [Fact]
    public void MissingSettingsFileGivesDefaults()
    {
        using var folder = new TempFolder();
        var settings = new SettingsStore(folder.Combine("settings.json")).Load();

        Assert.Equal(5595, settings.Backend.Port);
        Assert.Equal(1, settings.Servers.Instances);
        Assert.Equal(1, settings.Servers.BattleRoyaleInstances);
        Assert.Equal(180, settings.Servers.ReadyTimeoutSeconds);
        Assert.Equal(DllSource.Release, settings.Dlls.Source);
        Assert.Equal("PongooDev/CoreV2", settings.Dlls.Repository);
        Assert.True(settings.Servers.Enabled);
    }

    [Fact]
    public void TheWrapLinesChoiceIsSavedAndKeepsOtherSettings()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        var host = new LauncherHost(paths);
        var updated = SettingsStore.Clone(host.Settings);
        updated.PlayerName = "MrPodge6";
        host.SaveSettings(updated);

        host.SaveLogWrap(true);

        Assert.True(host.Settings.WrapLogLines);
        var reloaded = new SettingsStore(paths.Settings).Load();
        Assert.True(reloaded.WrapLogLines);
        Assert.Equal("MrPodge6", reloaded.PlayerName);

        host.SaveLogWrap(false);
        Assert.False(new SettingsStore(paths.Settings).Load().WrapLogLines);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0\0\0\0")]
    public void SettingsLeftUnreadableByABluescreenComeBackFromTheirBackup(string damage)
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Path);
        new SettingsStore(paths.Settings).Save(new LauncherSettings { PlayerName = "Jonesy", SetupComplete = true });
        // Settings saved by an earlier launcher have no backup until they are first read.
        File.Delete(new SettingsStore(paths.Settings).BackupPath);
        new SettingsStore(paths.Settings).Load();
        File.WriteAllText(paths.Settings, damage);

        var store = new SettingsStore(paths.Settings);
        var settings = store.Load();

        Assert.Equal("Jonesy", settings.PlayerName);
        Assert.True(settings.SetupComplete);
        Assert.NotNull(store.Recovered);
        Assert.Equal(damage, File.ReadAllText(store.DamagedPath));

        store.Save(settings);
        Assert.Equal("Jonesy", store.Load().PlayerName);
        Assert.Null(store.Recovered);
    }

    [Fact]
    public void UnreadableSettingsWithoutABackupAreKeptBesideTheNewOnes()
    {
        using var folder = new TempFolder();
        var store = new SettingsStore(folder.Combine("settings.json"));
        File.WriteAllText(store.FilePath, "{ \"PlayerName\": \"Jonesy\",");

        Assert.ThrowsAny<IOException>(() => store.Load());
        store.Save(new LauncherSettings());

        Assert.Contains("Jonesy", File.ReadAllText(store.DamagedPath));
    }

    [Fact]
    public async Task AWindowSizeThatCannotBeSavedDoesNotStopTheLauncherFromClosing()
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Path);
        // A folder in the settings' place: every save fails, as on a full disk.
        Directory.CreateDirectory(paths.Settings);
        var host = new LauncherHost(paths);

        host.SaveWindowSize(1200, 800);

        Assert.Equal(1200, host.Settings.WindowWidth);
        await host.DisposeAsync();
        Assert.Contains("Couldn't save", File.ReadAllText(Path.Combine(paths.Logs, "Launcher.log")));
    }

    [Fact]
    public void SettingsRoundTripAndClamp()
    {
        using var folder = new TempFolder();
        var store = new SettingsStore(folder.Combine("settings.json"));
        var settings = new LauncherSettings { PlayerName = "  Player  ", Password = "  MySecret  " };
        settings.Servers.Instances = 99;
        settings.Dlls.Source = DllSource.Local;
        settings.Builds.Add(new BuildSettings { Name = "Cert", ServerDlls = [DllRole.Server] });
        store.Save(settings);

        var loaded = store.Load();
        Assert.Equal("Player", loaded.PlayerName);
        Assert.Equal("MySecret", loaded.Password);
        Assert.Equal(SettingsStore.MaxInstances, loaded.Servers.Instances);
        Assert.Equal(DllSource.Local, loaded.Dlls.Source);
        Assert.Equal([DllRole.Server], loaded.Builds.Single().ServerDlls);
        Assert.Contains("\"Local\"", File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void SettingsSavedWithTheOldServerRegionStillLoadAndDropIt()
    {
        // The region moved to the backend's admin panel (Core-Launcher #8): a saved one is ignored and not saved again.
        using var folder = new TempFolder();
        var store = new SettingsStore(folder.Combine("settings.json"));
        File.WriteAllText(store.FilePath, $$$"""{"Version": {{{SettingsStore.CurrentVersion}}}, "Servers": {"Instances": 1, "Region": "EU"}}""");
        var settings = store.Load();
        Assert.Equal(1, settings.Servers.Instances);

        store.Save(settings);
        Assert.DoesNotContain("Region", File.ReadAllText(store.FilePath));
        Assert.Equal(1, store.Load().Servers.Instances);
    }

    [Fact]
    public void OlderSettingsLoseForceLogFlushOnce()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("settings.json");
        File.WriteAllText(path, """
            {
              "SetupComplete": true,
              "Builds": [
                { "Name": "Cert CL-3532353", "ClientArguments": "-epicapp=Fortnite -SkipPatchCheck -FORCELOGFLUSH",
                  "ServerArguments": "-epicapp=Fortnite -forcelogflush -nullrhi" }
              ]
            }
            """);
        var store = new SettingsStore(path);

        var migrated = store.Load();
        Assert.Equal(SettingsStore.CurrentVersion, migrated.Version);
        Assert.Equal("-epicapp=Fortnite -SkipPatchCheck", migrated.Builds[0].ClientArguments);
        Assert.Equal("-epicapp=Fortnite -nullrhi -McpRegion=NA", migrated.Builds[0].ServerArguments);
        Assert.DoesNotContain("FORCELOGFLUSH", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase);

        migrated.Builds[0].ClientArguments += " -FORCELOGFLUSH";
        store.Save(migrated);
        Assert.EndsWith("-FORCELOGFLUSH", store.Load().Builds[0].ClientArguments);
    }

    [Fact]
    public void SavedCertServersGetTheirRegionOnce()
    {
        using var folder = new TempFolder();
        var certFolder = folder.Combine("Cert");
        Directory.CreateDirectory(Path.Combine(certFolder, "Engine", "Build"));
        File.WriteAllText(Path.Combine(certFolder, BuildVersion.RelativePath), CertBuildVersion);
        var path = folder.Combine("settings.json");
        File.WriteAllText(path, $$"""
            {
              "Version": 1,
              "Builds": [
                { "Name": "My Cert", "Path": {{System.Text.Json.JsonSerializer.Serialize(certFolder)}}, "ClientArguments": "-epicportal", "ServerArguments": "-epicportal -nullrhi" },
                { "Name": "Cert CL-3532353 (2)", "Path": "Z:\\gone", "ServerArguments": "-epicportal -mcpregion=EU" },
                { "Name": "Other CL-3968866", "Path": "Z:\\gone", "ServerArguments": "-epicportal" }
              ]
            }
            """);

        var builds = new SettingsStore(path).Load().Builds;

        Assert.Equal(KnownBuilds.Cert, builds[0].Changelist);
        Assert.Equal("-epicportal -nullrhi -McpRegion=NA", builds[0].ServerArguments);
        Assert.Equal("-epicportal", builds[0].ClientArguments);
        Assert.Equal(KnownBuilds.Cert, builds[1].Changelist);
        Assert.Equal("-epicportal -mcpregion=EU", builds[1].ServerArguments);
        Assert.Equal(0, builds[2].Changelist);
        Assert.Equal("-epicportal", builds[2].ServerArguments);
    }

    [Fact]
    public void ServerLoginNumbersEachInstance()
    {
        Assert.Equal("CoreServer2", new ServerSettings().LoginFor(2));

        // A login without {n} still gives each server its own account (CoreV2 #280).
        var servers = new ServerSettings { Login = "Server" };
        Assert.Equal("Server1", servers.LoginFor(1));
        Assert.Equal("Server2", servers.LoginFor(2));
        servers.Login = "Server1";
        Assert.NotEqual(servers.LoginFor(1), servers.LoginFor(2));
    }

    [Fact]
    public void ServersOnAFriendsBackendLogInUnderThisPcsName()
    {
        // The friend's own servers are CoreServer{n}: this PC's are CoreServer-<PC>-{n}, which Core-Backend takes as server accounts.
        var servers = new ServerSettings();
        Assert.Equal("CoreServer-DESKTOP7AB-1", servers.RemoteLoginFor(1, "DESKTOP-7AB"));
        Assert.Equal("CoreServer-ABCDEFGHIJ-12", servers.RemoteLoginFor(12, "ABCDEFGHIJKLMNOP"));
        Assert.Equal("CoreServer-PC-3", servers.RemoteLoginFor(3, "-_- ."));

        servers.RemoteName = "Tom's PC 2";
        Assert.Equal("CoreServer-TomsPC2-2", servers.RemoteLoginFor(2, "DESKTOP-7AB"));

        // A login changed from the default is the player's choice: used as it is.
        servers.Login = "CoreServer10{n}";
        Assert.Equal("CoreServer102", servers.RemoteLoginFor(2, "DESKTOP-7AB"));
    }

    [Fact]
    public void RunningServersMoveWhenTheBackendTheyLogInToChanges()
    {
        BackendSettings Local() => new();
        BackendSettings Friend(string address) => new() { UseRemote = true, Remote = new RemoteBackend { Name = "Sam", Address = address } };

        Assert.True(LauncherHost.ServersMove(Local(), Friend("203.0.113.7")));
        Assert.True(LauncherHost.ServersMove(Friend("203.0.113.7"), Local()));
        Assert.True(LauncherHost.ServersMove(Friend("203.0.113.7"), Friend("203.0.113.8")));
        Assert.False(LauncherHost.ServersMove(Friend("203.0.113.7"), Friend(" 203.0.113.7 ")));
        Assert.False(LauncherHost.ServersMove(Local(), new BackendSettings { Remote = new RemoteBackend { Address = "203.0.113.7" } }));
    }

    [Fact]
    public void BuildVersionParsesTheCertBuild()
    {
        var version = BuildVersion.Parse(CertBuildVersion);
        Assert.Equal(3532353, version.Changelist);
        Assert.Equal("4.16.0", version.EngineVersion);
        Assert.Equal("++Fortnite+Release-Cert", version.BranchName);
    }

    [Fact]
    public void DetectorFindsTheRootFromAboveAndBelow()
    {
        using var folder = new TempFolder();
        var root = folder.Combine("++Fortnite+Cert-CL-3532353", "Fortnite");
        Directory.CreateDirectory(Path.Combine(root, "Engine", "Build"));
        Directory.CreateDirectory(Path.Combine(root, "FortniteGame", "Binaries", "Win64"));
        File.WriteAllText(Path.Combine(root, BuildVersion.RelativePath), CertBuildVersion);

        Assert.Equal(root, BuildDetector.Detect(root)!.Folder);
        Assert.Equal(root, BuildDetector.Detect(folder.Combine("++Fortnite+Cert-CL-3532353"))!.Folder);
        Assert.Equal(root, BuildDetector.Detect(Path.Combine(root, "FortniteGame", "Binaries", "Win64"))!.Folder);
        Assert.Equal(root, BuildDetector.Detect(folder.Path)!.Folder);

        // Two of them in there: neither is the one picked.
        var other = folder.Combine("Other", "Fortnite", "Engine", "Build");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "Build.version"), CertBuildVersion);
        Assert.Null(BuildDetector.Detect(folder.Path));
    }

    [Fact]
    public void KnownCertBuildGetsRunServerSettings()
    {
        var build = KnownBuilds.Create(@"F:\Builds\++Fortnite+Cert-CL-3532353\Fortnite", BuildVersion.Parse(CertBuildVersion), allowUnsupported: false);

        Assert.Equal("Fortnite 1.1 (Cert CL-3532353)", build.Name);
        Assert.True(build.UseHttpProxy);
        Assert.Equal([DllRole.Redirect, DllRole.Client], build.ClientDlls);
        Assert.Equal([DllRole.Redirect, DllRole.Server], build.ServerDlls);
        Assert.Contains("-nullrhi", build.ServerArguments);
        Assert.DoesNotContain("-nullrhi", build.ClientArguments);
        Assert.DoesNotContain("FORCELOGFLUSH", build.ClientArguments + build.ServerArguments);
        Assert.EndsWith("-McpRegion=NA", build.ServerArguments);
        Assert.Equal(3532353, build.Changelist);
        Assert.Equal(@"F:\Builds\++Fortnite+Cert-CL-3532353\Fortnite\FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe", build.ExecutablePath);
    }

    [Fact]
    public void UnknownBuildHasNoDlls()
    {
        var build = KnownBuilds.Create(@"F:\Builds\Other", new BuildVersion(4, 20, 0, 3968866, "++Fortnite+Release-3.4"), allowUnsupported: false);
        Assert.Equal("Fortnite 3.4 CL-3968866", build.Name);
        Assert.Empty(build.ServerDlls);
        Assert.Empty(build.ClientDlls);
    }

    private static readonly BuildVersion Unsupported = new(4, 20, 0, 3968866, "++Fortnite+Release-3.4");

    private static BuildSettings Cert(bool allowUnsupported) =>
        KnownBuilds.Create(@"F:\Builds\Cert", BuildVersion.Parse(CertBuildVersion), allowUnsupported);

    private static BuildSettings Other(string folder, int changelist, bool allowUnsupported) =>
        KnownBuilds.Create(folder, new BuildVersion(0, 0, 0, changelist, ""), allowUnsupported);

    private static string Json(BuildSettings build) => System.Text.Json.JsonSerializer.Serialize(build);

    [Fact]
    public void AllowUnsupportedBuildsIsOffByDefaultAndSaved()
    {
        using var folder = new TempFolder();
        var store = new SettingsStore(folder.Combine("settings.json"));
        Assert.False(store.Load().AllowUnsupportedBuilds);

        var settings = new LauncherSettings();
        settings.Builds.Add(KnownBuilds.Create(@"F:\Builds\Other", Unsupported, allowUnsupported: false));
        KnownBuilds.SetAllowUnsupported(settings, true);
        store.Save(settings);

        var loaded = store.Load();
        Assert.True(loaded.AllowUnsupportedBuilds);
        Assert.True(loaded.Builds.Single().CoreDefaultsAdded);
        Assert.True(KnownBuilds.CanPlay(loaded.Builds.Single()));
    }

    [Fact]
    public void SettingsFromBeforeTheSwitchLoadWithItOff()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("settings.json");
        File.WriteAllText(path, """
            { "Version": 2, "Builds": [ { "Name": "Fortnite 3.4 CL-3968866", "Changelist": 3968866, "ServerArguments": "-epicportal" } ] }
            """);

        var settings = new SettingsStore(path).Load();
        Assert.False(settings.AllowUnsupportedBuilds);
        Assert.False(settings.Builds[0].CoreDefaultsAdded);
        Assert.False(KnownBuilds.CanPlay(settings.Builds[0]));
    }

    [Fact]
    public void UnsupportedBuildAddedWithTheSwitchOnGetsCertsDefaults()
    {
        var build = KnownBuilds.Create(@"F:\Builds\Other", Unsupported, allowUnsupported: true);
        var cert = Cert(allowUnsupported: false);

        Assert.Equal("Fortnite 3.4 CL-3968866", build.Name);
        Assert.Equal(3968866, build.Changelist);
        Assert.Equal(@"F:\Builds\Other", build.Path);
        Assert.True(build.CoreDefaultsAdded);
        Assert.Equal(cert.UseHttpProxy, build.UseHttpProxy);
        Assert.Equal(cert.ClientDlls, build.ClientDlls);
        Assert.Equal(cert.ServerDlls, build.ServerDlls);
        Assert.Equal(cert.ClientArguments, build.ClientArguments);
        Assert.Equal(cert.ServerArguments, build.ServerArguments);
        Assert.EndsWith(KnownBuilds.CertServerRegion, build.ServerArguments);
        Assert.True(KnownBuilds.CanPlay(build));
        Assert.True(KnownBuilds.CanHost(build));
    }

    [Fact]
    public void TheSwitchDoesNotChangeSupportedBuilds()
    {
        var on = Cert(allowUnsupported: true);

        Assert.Equal(Json(Cert(allowUnsupported: false)), Json(on));
        Assert.False(on.CoreDefaultsAdded);
    }

    [Fact]
    public void UnsupportedBuildsCanPlayAndHostOnlyWithTheSwitchOn()
    {
        var build = KnownBuilds.Create(@"F:\Builds\Other", Unsupported, allowUnsupported: false);
        Assert.False(KnownBuilds.CanPlay(build));
        Assert.False(KnownBuilds.CanHost(build));
        Assert.Contains("doesn't support Fortnite 3.4 CL-3968866 yet", KnownBuilds.NotSupported(build, allowUnsupported: false));
        Assert.Contains("Turn on Allow unsupported builds", KnownBuilds.NotSupported(build, allowUnsupported: false));

        var settings = new LauncherSettings { Builds = [build] };
        KnownBuilds.SetAllowUnsupported(settings, true);
        Assert.True(KnownBuilds.CanPlay(build));
        Assert.True(KnownBuilds.CanHost(build));

        KnownBuilds.SetAllowUnsupported(settings, false);
        Assert.False(KnownBuilds.CanPlay(build));
        Assert.False(KnownBuilds.CanHost(build));
    }

    [Fact]
    public void WithTheSwitchOnAnUnsupportedBuildIsAWarning()
    {
        var build = KnownBuilds.Create(@"F:\Builds\Other", Unsupported, allowUnsupported: true);
        build.ServerDlls = [DllRole.Redirect];

        Assert.False(KnownBuilds.CanHost(build));
        Assert.Contains("Core DLLs turned off", KnownBuilds.NotSupported(build, allowUnsupported: true));
        Assert.DoesNotContain("doesn't support", KnownBuilds.NotSupported(build, allowUnsupported: true));
        Assert.Equal(
            "Fortnite 3.4 CL-3968866 isn't supported and may not work: Core is only tested on Fortnite 1.1 to 15.50, and support for Fortnite 16.00 and 16.10 is in progress.",
            KnownBuilds.UnsupportedWarning(build.Name));
    }

    [Fact]
    public void TurningTheSwitchOnGivesDefaultsOnlyToUntouchedUnsupportedBuilds()
    {
        var untouched = KnownBuilds.Create(@"F:\Builds\Other", Unsupported, allowUnsupported: false);
        untouched.ServerArguments += " -mcpregion=EU";
        var byHand = Other(@"F:\Builds\Mine", 15999999, allowUnsupported: false);
        byHand.ClientDlls = [DllRole.Redirect];
        var byHandBefore = Json(byHand);
        var cert = Cert(allowUnsupported: false);
        cert.UseHttpProxy = false;
        cert.ClientDlls = [];
        cert.ServerDlls = [];
        var certBefore = Json(cert);
        var settings = new LauncherSettings { Builds = [untouched, byHand, cert] };

        var changed = KnownBuilds.SetAllowUnsupported(settings, true);

        Assert.True(settings.AllowUnsupportedBuilds);
        Assert.Equal([untouched], changed);
        Assert.True(untouched.UseHttpProxy);
        Assert.Equal([DllRole.Redirect, DllRole.Client], untouched.ClientDlls);
        Assert.Equal([DllRole.Redirect, DllRole.Server], untouched.ServerDlls);
        Assert.Equal("-epicapp=Fortnite -epicenv=Prod -epicportal -SkipPatchCheck -nullrhi -nosplash -nosound -mcpregion=EU", untouched.ServerArguments);
        Assert.True(untouched.CoreDefaultsAdded);
        Assert.Equal(byHandBefore, Json(byHand));
        Assert.Equal(certBefore, Json(cert));
    }

    [Fact]
    public void TurningTheSwitchOffTakesBackOnlyUnchangedDefaults()
    {
        var added = KnownBuilds.Create(@"F:\Builds\Other", Unsupported, allowUnsupported: false);
        var addedBefore = Json(added);
        var changedSince = Other(@"F:\Builds\Mine", 15999999, allowUnsupported: true);
        var byHand = Other(@"F:\Builds\Third", 5046157, allowUnsupported: false);
        byHand.UseHttpProxy = true;
        byHand.ClientDlls = [DllRole.Redirect, DllRole.Client];
        var byHandBefore = Json(byHand);
        var settings = new LauncherSettings { Builds = [added, changedSince, byHand] };
        KnownBuilds.SetAllowUnsupported(settings, true);
        changedSince.ServerDlls = [DllRole.Redirect];

        var changed = KnownBuilds.SetAllowUnsupported(settings, false);

        Assert.False(settings.AllowUnsupportedBuilds);
        Assert.Equal([added], changed);
        Assert.Equal(addedBefore, Json(added));
        Assert.Equal([DllRole.Redirect], changedSince.ServerDlls);
        Assert.True(changedSince.UseHttpProxy);
        Assert.False(changedSince.CoreDefaultsAdded);
        Assert.Equal(byHandBefore, Json(byHand));
        Assert.True(KnownBuilds.CanPlay(byHand));
    }
}
