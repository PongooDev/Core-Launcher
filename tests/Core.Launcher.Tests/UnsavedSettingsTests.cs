using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>Leaving Settings asks "Save changes?" only when a value really differs from the saved one.</summary>
public sealed class UnsavedSettingsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly LauncherHost _host;
    private readonly List<bool> _finished = [];

    public UnsavedSettingsTests()
    {
        _host = new LauncherHost(new LauncherPaths(_folder.Combine("Launcher")));
        var saved = SettingsStore.Clone(_host.Settings);
        saved.Builds.Add(new BuildSettings { Name = "One", Path = _folder.Combine("One"), ClientDlls = [DllRole.Redirect, DllRole.Client] });
        saved.Builds.Add(new BuildSettings { Name = "Two", Path = _folder.Combine("Two") });
        saved.SelectedBuild = "One";
        _host.SaveSettings(saved);
    }

    public void Dispose()
    {
        _host.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _folder.Dispose();
    }

    private SettingsViewModel Open() => new(_host, _finished.Add);

    private static UnsavedChoice NotAsked() => throw new InvalidOperationException("nothing changed, so nothing may be asked");

    [Fact]
    public void AnUntouchedPageIsLeftWithoutAQuestion()
    {
        var page = Open();
        page.SelectedTab = 3;
        page.SelectedBuild = page.Builds[1];

        Assert.False(page.HasUnsavedChanges);
        Assert.True(page.CanLeave(NotAsked));
        Assert.Empty(_finished);
    }

    [Fact]
    public void AValuePutBackIsNoChange()
    {
        var page = Open();
        page.EditOnRelease = true;
        page.Builds[0].Name = "Other";
        page.Builds[0].ClientClient = false;
        Assert.True(page.HasUnsavedChanges);

        page.EditOnRelease = false;
        page.Builds[0].Name = "One ";
        page.Builds[0].ClientClient = true;
        Assert.False(page.HasUnsavedChanges);
    }

    [Fact]
    public void SettingsSavedElsewhereWhileThePageIsOpenAreNoChangeOfThePlayers()
    {
        var page = Open();
        var updated = SettingsStore.Clone(_host.Settings);
        updated.AskToOpenFirewall = !updated.AskToOpenFirewall;
        _host.SaveSettings(updated);

        Assert.False(page.HasUnsavedChanges);
    }

    [Fact]
    public void DontAskAgainOnAPromptOverThePageOutlivesItsSave()
    {
        var page = Open();
        var updated = SettingsStore.Clone(_host.Settings);
        updated.AskToOpenFirewall = false;
        updated.AskToTrustLocalHttps = false;
        _host.SaveSettings(updated);

        page.EditOnRelease = true;
        page.SaveCommand.Execute(null);

        Assert.True(_host.Settings.EditOnRelease);
        Assert.False(_host.Settings.AskToOpenFirewall);
        Assert.False(_host.Settings.AskToTrustLocalHttps);
    }

    [Fact]
    public void EveryKindOfEditIsAChange()
    {
        Action<SettingsViewModel>[] edits =
        [
            page => page.ResetOnRelease = true,
            page => page.Builds[1].Name = "Renamed",
            page => page.Builds[1].ClientArguments = "-log",
            page => page.RemoveBuildCommand.Execute(null),
            page => page.UseLocal = true,
            page => page.BackendRemote = true,
            page => page.Settings.Servers.Instances += 1,
        ];
        foreach (var edit in edits)
        {
            var page = Open();
            edit(page);
            Assert.True(page.HasUnsavedChanges);
        }
    }

    [Fact]
    public void SaveSavesAndLeaves()
    {
        var page = Open();
        page.ResetOnRelease = true;

        Assert.True(page.CanLeave(() => UnsavedChoice.Save));
        Assert.True(_host.Settings.ResetOnRelease);
        Assert.True(new SettingsStore(_host.Paths.Settings).Load().ResetOnRelease);
        Assert.Equal([true], _finished);
        Assert.False(Open().HasUnsavedChanges);
    }

    [Fact]
    public void DontSaveLeavesTheSavedSettingsAlone()
    {
        var page = Open();
        page.ResetOnRelease = true;

        Assert.True(page.CanLeave(() => UnsavedChoice.Discard));
        Assert.False(_host.Settings.ResetOnRelease);
    }

    [Fact]
    public void StayKeepsThePageAndItsEdits()
    {
        var page = Open();
        page.ResetOnRelease = true;

        Assert.False(page.CanLeave(() => UnsavedChoice.Stay));
        Assert.True(page.ResetOnRelease);
        Assert.True(page.HasUnsavedChanges);
        Assert.False(_host.Settings.ResetOnRelease);
    }

    [Fact]
    public void SettingsThatCantBeSavedKeepThePageOpenAndSayWhy()
    {
        var page = Open();
        page.Builds[1].Name = "One";

        Assert.False(page.CanLeave(() => UnsavedChoice.Save));
        Assert.Equal("Every build needs its own name", page.Message);
        Assert.Empty(_finished);
        Assert.Equal(["One", "Two"], _host.Settings.Builds.Select(build => build.Name));
    }
}
