using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting.Paks;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>One build's paks in Settings → Builds. What it changes is kept at once, without the page's Save, as files are copied and deleted.</summary>
public sealed partial class UserPaksViewModel : ObservableObject
{
    private readonly UserPaks _paks;
    private readonly BuildSettings _build;

    public UserPaksViewModel(UserPaks paks, BuildSettings build)
    {
        _paks = paks;
        _build = build;
        Refresh();
    }

    /// <summary>Asks for the files to add; empty when the player cancels.</summary>
    public Func<IReadOnlyList<string>>? PickFiles { get; set; }

    public ObservableCollection<UserPakRow> Paks { get; } = [];

    /// <summary>
    /// What the list does, and that servers don't need the paks. Before 8.40 the engine itself mounts everything in the
    /// Paks folder, so a server that starts while the game is open gets them too.
    /// </summary>
    public string Intro => "Add your own .pak files for this game version, custom skins for example. They load when you start the game; changes here are kept without Save and count from its next start. "
        + "If two change the same thing, the lower one wins. Game servers don't need them"
        + (_build.Changelist < UserPaks.FirstRefusingUnsigned ? ", but on this version one that starts while your game is open loads them too." : ".");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; set; } = "";

    public bool HasMessage => Message.Length > 0;

    [RelayCommand]
    private async Task AddAsync()
    {
        var files = PickFiles?.Invoke() ?? [];
        if (files.Count == 0)
        {
            return;
        }

        Message = files.Count == 1 ? $"Checking and copying {Path.GetFileName(files[0])}…" : $"Checking and copying {files.Count} files…";
        var problems = await Task.Run(() => files.Select(file => _paks.Add(_build, file)).OfType<string>().ToList());
        Message = string.Join(Environment.NewLine, problems);
        Refresh();
    }

    [RelayCommand]
    private void OpenFolder()
    {
        try
        {
            var folder = Directory.CreateDirectory(_paks.FolderOf(_build)).FullName;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Message = $"Couldn't open the folder: {exception.Message}";
        }
    }

    internal void SetEnabled(UserPakRow row, bool enabled)
    {
        Message = _paks.SetEnabled(_build, row.File, enabled) ?? "";
        if (HasMessage)
        {
            Refresh();
        }
    }

    internal void Remove(UserPakRow row)
    {
        Message = _paks.Remove(_build, row.File) ?? "";
        Refresh();
    }

    private void Refresh()
    {
        Paks.Clear();
        foreach (var pak in _paks.List(_build))
        {
            Paks.Add(new UserPakRow(this, pak));
        }
    }
}

public sealed partial class UserPakRow(UserPaksViewModel owner, UserPak pak) : ObservableObject
{
    private bool _enabled = pak.Enabled;

    public string File => pak.File;

    public string Size => pak.Size >= 1024 * 1024 ? $"{pak.Size / (1024.0 * 1024):0.#} MB" : $"{Math.Max(1, pak.Size / 1024)} KB";

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value))
            {
                owner.SetEnabled(this, value);
            }
        }
    }

    [RelayCommand]
    private void Remove() => owner.Remove(this);
}
