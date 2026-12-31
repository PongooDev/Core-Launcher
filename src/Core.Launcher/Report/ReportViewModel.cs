using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Logging;

namespace Core.Launcher;

/// <summary>What <see cref="ReportViewModel"/> does outside the launcher.</summary>
/// <param name="Pack">Makes the zip, the logs of that part first; the text goes into its about.txt. Null when it can't be written.</param>
/// <param name="Show">Marks a file in Explorer.</param>
public sealed record ReportDoors(Func<ReportAbout, string, Task<LogBundleResult?>> Pack, Action<string> Open, Action<string> Show, Action<string> Copy);

/// <summary>
/// Report a bug: what it is about, what happened, done. It opens the right form on GitHub with what the launcher knows filled in
/// and lays the packed logs beside it; without a GitHub account the same goes to the Discord. Sends nothing by itself.
/// </summary>
public sealed partial class ReportViewModel : ObservableObject
{
    /// <summary>More doesn't fit into a link in most languages.</summary>
    public const int MaxWords = 600;

    private readonly ReportFacts _facts;
    private readonly LogRedactor _redactor;
    private readonly ReportDoors _doors;
    private LogBundleResult? _logs;

    public ReportViewModel(ReportFacts facts, LogRedactor redactor, ReportDoors doors, string words = "", ReportAbout? about = null)
    {
        (_facts, _redactor, _doors) = (facts, redactor, doors);
        Words = words.Length <= MaxWords ? words : words[..MaxWords];
        About = about;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Question), nameof(Game), nameof(Backend), nameof(Launcher), nameof(Idea), nameof(HasLogs))]
    public partial ReportAbout? About { get; set; }

    /// <summary>All of it is filled in, so the form opens without another click.</summary>
    public bool SendsAtOnce { get; init; }

    [ObservableProperty]
    public partial string Words { get; set; }

    [ObservableProperty]
    public partial string Problem { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Editable))]
    public partial bool Busy { get; set; }

    /// <summary>The form is open, or the message for the Discord is ready.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Asking), nameof(OnGitHub), nameof(HasLogs), nameof(LogsMissing))]
    public partial bool Sent { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnGitHub), nameof(OffDiscord))]
    public partial bool OnDiscord { get; set; }

    /// <summary>The player's text didn't fit into the link, so it was copied.</summary>
    [ObservableProperty]
    public partial bool Cut { get; set; }

    [ObservableProperty]
    public partial string CopyLabel { get; set; } = "Copy the details";

    public bool Editable => !Busy;

    public bool Asking => !Sent;

    public bool OnGitHub => Sent && !OnDiscord;

    public bool OffDiscord => !OnDiscord;

    public bool HasLogs => Sent && _logs is not null && About != ReportAbout.Idea;

    public bool LogsMissing => Sent && _logs is null && About != ReportAbout.Idea;

    public string ZipName => _logs is null ? "" : System.IO.Path.GetFileName(_logs.Path);

    public string Question => About == ReportAbout.Idea ? "What is your idea?" : "What happened?";

    // One property a choice: a radio button's two-way binding needs no converter then.
    public bool Game { get => About == ReportAbout.Game; set => Choose(ReportAbout.Game, value); }

    public bool Backend { get => About == ReportAbout.Backend; set => Choose(ReportAbout.Backend, value); }

    public bool Launcher { get => About == ReportAbout.Launcher; set => Choose(ReportAbout.Launcher, value); }

    public bool Idea { get => About == ReportAbout.Idea; set => Choose(ReportAbout.Idea, value); }

    private void Choose(ReportAbout about, bool chosen)
    {
        if (chosen)
        {
            About = about;
            Problem = "";
        }
    }

    partial void OnWordsChanged(string value) => Problem = "";

    [RelayCommand]
    private async Task SendAsync()
    {
        if (await PrepareAsync() is not { } about)
        {
            return;
        }

        var link = BugReport.Link(about, Words, _facts, _redactor);
        if (link.Cut)
        {
            Copy();
        }

        try
        {
            _doors.Open(link.Url);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Problem = "Your browser didn't open. Try again, or use the Discord below.";
            return;
        }

        (Cut, OnDiscord, Sent) = (link.Cut, false, true);
        // After the browser, so that the file lies on top of it.
        ShowZip();
    }

    [RelayCommand]
    private async Task UseDiscordAsync()
    {
        if (Sent)
        {
            OnDiscord = true;
        }
        else if (await PrepareAsync() is not null)
        {
            (OnDiscord, Sent) = (true, true);
            ShowZip();
        }
    }

    /// <summary>What it is about once there is all a report needs, the logs packed; null when something is missing.</summary>
    private async Task<ReportAbout?> PrepareAsync()
    {
        if (Busy)
        {
            return null;
        }

        Problem = About is null ? "Pick what it is about." : string.IsNullOrWhiteSpace(Words) ? "Say it in a few words." : "";
        if (Problem.Length > 0 || About is not { } about)
        {
            return null;
        }

        if (about != ReportAbout.Idea)
        {
            Busy = true;
            try
            {
                _logs = await _doors.Pack(about, BugReport.Details(about, Words, _facts, _redactor));
                OnPropertyChanged(nameof(ZipName));
            }
            finally
            {
                Busy = false;
            }
        }

        return about;
    }

    [RelayCommand]
    private void LookUp() => _doors.Open(BugReport.Known(About ?? ReportAbout.Game, Words, _redactor));

    [RelayCommand]
    private void ShowZip()
    {
        if (HasLogs)
        {
            _doors.Show(_logs!.Path);
        }
    }

    [RelayCommand]
    private void OpenDiscord() => _doors.Open(CoreLinks.Discord);

    [RelayCommand]
    private void Copy()
    {
        try
        {
            _doors.Copy(BugReport.Details(About ?? ReportAbout.Game, Words, _facts, _redactor));
            CopyLabel = "Copied";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            CopyLabel = "Try again";
        }
    }
}
