using System.Text.Json.Nodes;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>What a player brings from an older launcher or plays on with an older backend still works.</summary>
public sealed class OlderLaunchersTests
{
    /// <summary>OldSettings\*.json: every setting changed from its default, five builds, two friends, one of them in use.</summary>
    public static TheoryData<string> Versions => [.. typeof(OlderLaunchersTests).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith("OldSettings/", StringComparison.Ordinal)).Select(name => name["OldSettings/".Length..^".json".Length])];

    private static string Saved(string version)
    {
        using var stream = typeof(OlderLaunchersTests).Assembly.GetManifestResourceStream($"OldSettings/{version}.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public async Task EverythingAnOlderLauncherSavedIsKept(string version)
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Combine("Launcher"));
        Directory.CreateDirectory(paths.Root);
        var saved = Saved(version);
        await File.WriteAllTextAsync(paths.Settings, saved, TestContext.Current.CancellationToken);

        await using (var host = new LauncherHost(paths))
        {
            Assert.True(host.Settings.SetupComplete);
            Assert.Equal(5, host.Settings.Builds.Count);
            Assert.Equal("Jonesy", host.Settings.PlayerName);
            Assert.Equal(host.Settings.Builds[3], host.Settings.FindSelectedBuild());
            // As the Settings page does: a copy, one change, saved.
            var updated = SettingsStore.Clone(host.Settings);
            updated.WrapLogLines = true;
            host.SaveSettings(updated);
        }

        var lost = new List<string>();
        Compare("", JsonNode.Parse(saved)!, JsonNode.Parse(await File.ReadAllTextAsync(paths.Settings, TestContext.Current.CancellationToken))!, lost);
        // Region left the settings in v1.0.2: the backend has it now. Version and WrapLogLines are this test's own changes.
        // An explicit off before v1.8.4 can't be told from its default (SettingsStore.CurrentVersion 4).
        lost.RemoveAll(line => line.StartsWith("Version:", StringComparison.Ordinal) || line.StartsWith("WrapLogLines:", StringComparison.Ordinal)
            || line.StartsWith("Servers.Region:", StringComparison.Ordinal)
            || (line.StartsWith("Servers.HostCreative:", StringComparison.Ordinal) && (int)JsonNode.Parse(saved)!["Version"]! < 4));
        Assert.Empty(lost);
    }

    private static void Compare(string path, JsonNode? before, JsonNode? after, List<string> lost)
    {
        if (before is JsonObject was && after is JsonObject now)
        {
            foreach (var (name, value) in was)
            {
                Compare(path.Length == 0 ? name : $"{path}.{name}", value, now[name], lost);
            }
        }
        else if (before is JsonArray list && after is JsonArray kept && list.Count == kept.Count)
        {
            for (var index = 0; index < list.Count; ++index)
            {
                Compare($"{path}[{index}]", list[index], kept[index], lost);
            }
        }
        else if (!JsonNode.DeepEquals(before, after))
        {
            lost.Add($"{path}: {before?.ToJsonString()} became {after?.ToJsonString() ?? "nothing"}");
        }
    }

    [Theory]
    [InlineData("v1.0.0")]
    [InlineData("v1.9.18")]
    public async Task ADamagedFileComesBackFromTheOlderLaunchersCopy(string version)
    {
        using var folder = new TempFolder();
        var paths = new LauncherPaths(folder.Path);
        await File.WriteAllTextAsync(paths.Settings + ".bak", Saved(version), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(paths.Settings, Saved(version)[..700], TestContext.Current.CancellationToken);
        await using var host = new LauncherHost(paths);
        Assert.Equal((true, 5, "hunter-22", "203.0.113.7:5600"), (host.Settings.SetupComplete, host.Settings.Builds.Count, host.Settings.Password, host.Settings.Backend.Remote.Address));
    }

    /// <summary>
    /// Sign-in, Home's numbers, presence and the pages on a running Core-Backend of any age: an answer or a plain sentence,
    /// never an exception a page doesn't expect. Its port, 5711 to 5799, in CORE_OLD_BACKEND_PORT.
    /// </summary>
    [Fact]
    public async Task AnOlderBackendIsQuiet()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("CORE_OLD_BACKEND_PORT"), out var port))
        {
            Assert.Skip("Set CORE_OLD_BACKEND_PORT to a throwaway Core-Backend's port to run this");
        }

        Assert.InRange(port, 5711, 5799);
        var cancel = TestContext.Current.CancellationToken;
        using var folder = new TempFolder();
        await using var host = new LauncherHost(new LauncherPaths(folder.Combine("Launcher")));
        var settings = SettingsStore.Clone(host.Settings);
        settings.PlayerName = "Jonesy";
        (settings.Backend.UseRemote, settings.Backend.Remote.Address) = (true, $"127.0.0.1:{port}");
        host.SaveSettings(settings);
        var backend = Assert.IsType<BackendEndpoint>(host.PlayerBackend);

        using var http = BackendProfileTransfer.CreateHttpClient();
        var check = await RemoteBackendCheck.CheckAsync(http, backend, cancel);
        Assert.True(check.Reachable, check.Message);
        var stats = new StatsViewModel(host, http);
        await stats.RefreshAsync(again: true);
        // Backends of October have no stats yet, and no /core/api/status with what the sign-in needs.
        Assert.True(stats.HasStats || stats.Note == "This backend has no stats to show.", stats.Note);
        Assert.True(!stats.HasStats || await BackendAuthClient.GetAuthRequirementsAsync(http, backend, "Jonesy", cancel) is not null);
        var signIn = await BackendAuthClient.SignInAsync(http, backend, "Jonesy", "unused", cancel);
        Assert.True(signIn.Result.Succeeded, signIn.Result.ErrorMessage);

        var presence = await BackendPresence.ReadAsync(http, backend, "Jonesy", default, cancel);
        Assert.True(presence.Presence is not null || presence.Unsupported);
        var sessions = new BackendSessions(http, TimeProvider.System);
        await sessions.RefreshAsync(backend, cancel);
        await sessions.ListAsync(backend, cancel);
        await new BackendDemand(http, TimeProvider.System).RefreshAsync(backend, cancel);
        await new BackendRegion(http, TimeProvider.System).RefreshAsync(backend, cancel);
        await BackendProfileTransfer.HostedAsync(http, backend, cancel);

        var said = new List<string>();
        await SayAsync<IslandException>(() => BackendIslands.ListAsync(http, backend, signIn.AccessToken!, 9729458, cancel));
        await SayAsync<ProfileTransferException>(() => BackendProfileTransfer.InfoAsync(http, backend, signIn.AccessToken!, cancel));
        await SayAsync<RemoteAdminException>(() => BackendRemoteAdmin.ReadAsync(http, backend, cancel));
        TestContext.Current.SendDiagnosticMessage($"{check.Message}; presence {presence}; {string.Join("; ", said)}");
        Assert.All(said, line => Assert.True(line == "ok" || line.Contains("newer Core-Backend", StringComparison.Ordinal), line));

        async Task SayAsync<T>(Func<Task> ask) where T : Exception
        {
            try
            {
                await ask();
                said.Add("ok");
            }
            catch (T exception)
            {
                said.Add(exception.Message);
            }
        }
    }
}
