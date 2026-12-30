using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// The Move profile page: the player's profile brought from a friend's backend to their own ("Get my profile"), or from
/// their own to the friend's ("Send my profile"). Both take the same steps: sign in to each backend with the account
/// there, say yes to replacing what is on the receiving side, ask the friend, wait for their yes, and then it moves by
/// itself. The receiving backend backs up what it replaces, and a backup on the player's own comes back with Restore.
/// On the PC that hosts, the page also shows the requests of the players on its backend, to allow or refuse.
/// </summary>
public sealed partial class ProfileTransferViewModel : ObservableObject
{
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(3);

    /// <summary>How often in a row, and for how long, a friend's backend may not answer before the request is given up.</summary>
    private const int LooksWithoutAnswer = 20;
    private static readonly TimeSpan WithoutAnswer = TimeSpan.FromMinutes(2);

    private readonly Func<BackendEndpoint?> _own;
    private readonly Func<LauncherSettings> _settings;
    private readonly Action<string, string> _toast;
    private readonly Action<string> _log;
    private readonly HttpClient _http;
    private readonly HashSet<string> _announced = [];
    private CancellationTokenSource? _running;
    private byte[]? _fetched;
    private bool _hostedUnsupported;
    private bool _checkingHosted;

    /// <param name="own">This PC's own backend while it is ready; null when none runs (playing on a friend's).</param>
    /// <param name="http">For tests; the real one goes straight to the backends, without a proxy or redirects.</param>
    public ProfileTransferViewModel(Func<BackendEndpoint?> own, Func<LauncherSettings> settings, Action<string, string> toast, Action<string> log, HttpClient? http = null)
    {
        _own = own;
        _settings = settings;
        _toast = toast;
        _log = log;
        _http = http ?? BackendProfileTransfer.CreateHttpClient();
    }

    /// <summary>Asks "replace?": (title, what is replaced) → the player's yes. Without one nothing is ever replaced.</summary>
    public Func<string, string, bool>? ConfirmReplace { get; set; }

    /// <summary>The wait between two looks at a request (tests make it short).</summary>
    internal Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    /// <summary>The saved friends, to pick one instead of typing an address.</summary>
    public ObservableCollection<RemoteBackend> Friends { get; } = [];

    [ObservableProperty]
    public partial bool HasFriends { get; set; }

    [ObservableProperty]
    public partial RemoteBackend? SelectedFriend { get; set; }

    [ObservableProperty]
    public partial string FriendAddress { get; set; } = "";

    [ObservableProperty]
    public partial string FriendAccount { get; set; } = "";

    /// <summary>The password of the account there. Kept only while the launcher runs.</summary>
    public string FriendPassword { get; set; } = "";

    [ObservableProperty]
    public partial string OwnAccount { get; set; } = "";

    public string OwnPassword { get; set; } = "";

    /// <summary>Counts the times the passwords were filled in from Home, for the page's password boxes.</summary>
    [ObservableProperty]
    public partial int PasswordsFilled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Idle))]
    public partial bool Busy { get; set; }

    public bool Idle => !Busy;

    /// <summary>"Waiting for your friend to allow it…".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string Status { get; set; } = "";

    public bool HasStatus => Status.Length > 0;

    /// <summary>What to tell the friend when the account on their backend has no password: "123 456".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCode))]
    public partial string Code { get; set; } = "";

    public bool HasCode => Code.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; set; } = "";

    public bool HasError => Error.Length > 0;

    /// <summary>A profile already fetched that the player's own backend couldn't take yet (their game was open).</summary>
    [ObservableProperty]
    public partial bool CanFinish { get; set; }

    /// <summary>"Your account Player here: Battle Royale level 12 · ...", or why there is nothing to say.</summary>
    [ObservableProperty]
    public partial string OwnText { get; set; } = "";

    /// <summary>The player's own backend isn't running, so there is nothing to move to or from.</summary>
    [ObservableProperty]
    public partial bool OwnMissing { get; set; }

    public ObservableCollection<ProfileBackupRowViewModel> Backups { get; } = [];

    [ObservableProperty]
    public partial bool HasBackups { get; set; }

    /// <summary>The requests of players on this PC's backend.</summary>
    public ObservableCollection<HostedRequestRowViewModel> Requests { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NavText))]
    public partial int WaitingRequests { get; set; }

    /// <summary>The sidebar's words: how many requests wait for this PC's host.</summary>
    public string NavText => WaitingRequests > 0 ? $"Move profile ({WaitingRequests})" : "Move profile";

    partial void OnSelectedFriendChanged(RemoteBackend? value)
    {
        if (value is not null)
        {
            FriendAddress = value.Address;
        }
    }

    /// <summary>The page was opened: the saved friends, Home's player, and the player's own backend as it is now.</summary>
    public async Task OpenAsync()
    {
        var settings = _settings();
        Friends.Clear();
        foreach (var friend in settings.Backend.SavedRemotes)
        {
            Friends.Add(friend.Copy());
        }

        HasFriends = Friends.Count > 0;

        if (FriendAddress.Length == 0)
        {
            SelectedFriend = Friends.FirstOrDefault(friend => friend.Address == settings.Backend.Remote.Address) ?? (Friends.Count == 1 ? Friends[0] : null);
        }

        if (OwnAccount.Length == 0)
        {
            OwnAccount = settings.PlayerName.Trim();
            OwnPassword = settings.Password;
        }

        if (FriendAccount.Length == 0)
        {
            FriendAccount = settings.PlayerName.Trim();
            FriendPassword = settings.Password;
        }

        ++PasswordsFilled;
        _hostedUnsupported = false;
        await CheckHostedAsync();
        if (!Busy)
        {
            await ShowOwnAsync();
        }
    }

    [RelayCommand]
    private Task Retrieve() => MoveAsync(ProfileTransferKind.Retrieve);

    [RelayCommand]
    private Task Import() => MoveAsync(ProfileTransferKind.Import);

    internal async Task MoveAsync(ProfileTransferKind kind)
    {
        if (Busy)
        {
            return;
        }

        using var running = _running = new CancellationTokenSource();
        var cancellation = running.Token;
        Busy = true;
        (Error, Code, CanFinish, _fetched) = ("", "", false, null);
        ProfileRequest? request = null;
        SignedIn? friend = null;
        try
        {
            Status = "Signing in to both backends…";
            var ownBackend = OwnBackend();
            if (!BackendEndpoint.TryParse(FriendAddress, out var friendBackend, out var problem))
            {
                throw new ProfileTransferException(problem);
            }

            if (friendBackend == ownBackend)
            {
                throw new ProfileTransferException("That address is your own backend. Enter your friend's.");
            }

            friend = await SignInAsync(friendBackend, FriendAccount, FriendPassword, "your account on your friend's backend", cancellation);
            var own = await SignInAsync(ownBackend, OwnAccount, OwnPassword, "your account on your own backend", cancellation);
            var there = await BackendProfileTransfer.InfoAsync(_http, friend.Backend, friend.Token, cancellation);
            var ownInfo = await BackendProfileTransfer.InfoAsync(_http, own.Backend, own.Token, cancellation);
            var (from, to) = kind == ProfileTransferKind.Retrieve ? (there, ownInfo) : (ownInfo, there);
            if (from.FormatVersion > to.FormatVersion)
            {
                throw new ProfileTransferException(kind == ProfileTransferKind.Retrieve
                    ? "Your friend's Core-Backend is newer than yours. Update yours (Settings → Backend), then try again."
                    : "Your Core-Backend is newer than your friend's. Ask them to update theirs, then try again.");
            }

            if (from.Summary is null)
            {
                throw new ProfileTransferException($"{from.Account} has no progress on {(kind == ProfileTransferKind.Retrieve ? "your friend's" : "your own")} backend yet, so there is nothing to move.");
            }

            if (there.InGame || ownInfo.InGame)
            {
                throw new ProfileTransferException("Close Fortnite first, and wait two minutes: a profile can't be moved while its account is in the game.");
            }

            // Asked before the friend is, so their yes is all it still waits for.
            if (ConfirmReplace?.Invoke("Replace this profile?", ReplaceQuestion(kind, from, to)) != true)
            {
                Status = "";
                return;
            }

            request = await BackendProfileTransfer.AskAsync(_http, friend.Backend, friend.Token, kind, cancellation);
            _log($"Move profile: asked {friend.Backend} to {(kind == ProfileTransferKind.Retrieve ? "take the profile from it" : "bring the profile to it")}");
            if (request.Code is { Length: 6 } code)
            {
                Code = $"{code[..3]} {code[3..]}";
            }

            request = await WaitAsync(friend, request, cancellation);
            Code = "";
            var done = await UntilOutOfGameAsync(friend, request, kind == ProfileTransferKind.Retrieve
                ? () => RetrieveNowAsync(friend, own, request, cancellation)
                : () => ImportNowAsync(friend, own, request, cancellation), cancellation);
            // Used up: nothing left to withdraw.
            request = null;
            if (done is not null)
            {
                Finished(done, kind);
            }
        }
        catch (ProfileTransferException exception)
        {
            Fail(exception.Message);
        }
        catch (OperationCanceledException)
        {
            Status = "Cancelled. Nothing was changed.";
        }
        finally
        {
            if (request is { State: ProfileRequestState.Waiting or ProfileRequestState.Allowed } && friend is not null)
            {
                await WithdrawAsync(friend, request);
            }

            Code = "";
            _running = null;
            Busy = false;
        }

        if (_own() is not null)
        {
            await ShowOwnAsync();
        }
    }

    [RelayCommand]
    private void Cancel() => _running?.Cancel();

    /// <summary>Puts a profile that was already fetched into the player's own backend, once their game is closed.</summary>
    [RelayCommand]
    private Task Finish() => DoAsync("Putting your profile in place…", async cancellation =>
    {
        if (_fetched is not { } profile)
        {
            return;
        }

        var own = await SignInAsync(OwnBackend(), OwnAccount, OwnPassword, "your account on your own backend", cancellation);
        // As in RetrieveNowAsync: a Cancel no longer stops it halfway.
        var done = await BackendProfileTransfer.ReplaceOwnAsync(_http, own.Backend, own.Token, profile, CancellationToken.None);
        (_fetched, CanFinish) = (null, false);
        Finished(done, ProfileTransferKind.Retrieve);
        await ShowOwnAsync();
    });

    internal Task RestoreAsync(ProfileBackupRowViewModel row)
    {
        if (Busy || ConfirmReplace?.Invoke("Put this backup back?",
                $"Your profile on your own backend is replaced by the backup from {row.When}{(row.Details.Length > 0 ? $" ({row.Details})" : "")}. What you have now is backed up first.") != true)
        {
            return Task.CompletedTask;
        }

        return DoAsync("Putting the backup back…", async cancellation =>
        {
            var own = await SignInAsync(OwnBackend(), OwnAccount, OwnPassword, "your account on your own backend", cancellation);
            Show(await BackendProfileTransfer.RestoreOwnAsync(_http, own.Backend, own.Token, row.Id, CancellationToken.None));
            Status = "Your backup is back.";
            _toast("Your profile's backup is back", "GoodBrush");
            _log($"Move profile: restored backup {row.Id}");
        });
    }

    /// <summary>
    /// The requests waiting on this PC's own backend, read by the launcher every so often: a new one is a toast on any page.
    /// An older backend without them isn't asked again until it restarts or the page is opened.
    /// </summary>
    public async Task CheckHostedAsync()
    {
        if (_own() is not { } own)
        {
            _hostedUnsupported = false;
            ShowHosted([]);
            return;
        }

        if (_hostedUnsupported || _checkingHosted)
        {
            return;
        }

        _checkingHosted = true;
        try
        {
            if (await BackendProfileTransfer.HostedAsync(_http, own) is { } requests)
            {
                ShowHosted(requests);
            }
            else
            {
                _hostedUnsupported = true;
                ShowHosted([]);
            }
        }
        catch (ProfileTransferException)
        {
            // The backend is restarting or gone; the next look tells.
        }
        finally
        {
            _checkingHosted = false;
        }
    }

    internal async Task AnswerAsync(HostedRequestRowViewModel row, bool allow)
    {
        if (_own() is not { } own)
        {
            return;
        }

        row.Error = "";
        try
        {
            ShowHosted(await BackendProfileTransfer.AnswerAsync(_http, own, row.Id, allow, row.Code));
            _toast(allow ? $"Allowed {row.DisplayName}'s request" : $"Refused {row.DisplayName}'s request", allow ? "GoodBrush" : "IdleBrush");
        }
        catch (ProfileTransferException exception)
        {
            row.Error = exception.Message;
            await CheckHostedAsync();
        }
    }

    private static string ReplaceQuestion(ProfileTransferKind kind, ProfileTransferInfo from, ProfileTransferInfo to)
    {
        var (there, here) = kind == ProfileTransferKind.Retrieve ? ("your friend's backend", "your own backend") : ("your own backend", "your friend's backend");
        var now = to.Summary is { } summary ? $"has now ({summary})" : "has now";
        return $"Everything {to.Account} on {here} {now} is replaced by {from.Account}'s profile from {there} ({from.Summary}). The two aren't mixed together.\n\n"
            + $"It happens by itself once your friend allows it. The old profile is backed up first, {(kind == ProfileTransferKind.Retrieve ? "and Restore on this page brings it back." : "and your friend can put it back in their admin panel.")}";
    }

    private async Task<ProfileRequest> WaitAsync(SignedIn friend, ProfileRequest request, CancellationToken cancellation)
    {
        Status = "Waiting for your friend to allow it: in their admin panel under Friends, or in their launcher under Move profile.";
        while (true)
        {
            await Delay(PollEvery, cancellation);
            request = await LookAsync(friend, request, cancellation);
            switch (request.State)
            {
                case ProfileRequestState.Waiting:
                    continue;
                case ProfileRequestState.Allowed:
                    return request;
                case ProfileRequestState.Refused:
                    throw new ProfileTransferException("Your friend refused the request. Nothing was changed.");
                case ProfileRequestState.Cancelled:
                    throw new ProfileTransferException("The request was replaced by a newer one from the same account. Nothing was changed.");
                default:
                    throw new ProfileTransferException("Your friend didn't answer in time. Nothing was changed; ask again when they are there.");
            }
        }
    }

    /// <summary>
    /// The request as it is now. A friend takes up to half an hour to answer, so a connection that is gone for a moment is
    /// waited out instead of giving the request up.
    /// </summary>
    private async Task<ProfileRequest> LookAsync(SignedIn friend, ProfileRequest request, CancellationToken cancellation)
    {
        var since = Stopwatch.StartNew();
        for (var look = 1; ; ++look)
        {
            try
            {
                return await BackendProfileTransfer.StateAsync(_http, friend.Backend, friend.Token, request, cancellation);
            }
            catch (ProfileTransferException exception) when (exception.StatusCode is 0 or >= 500 && look < LooksWithoutAnswer && since.Elapsed < WithoutAnswer)
            {
                await Delay(PollEvery, cancellation);
            }
        }
    }

    /// <summary>Runs an allowed move, waiting while either account's game is open for as long as the friend's yes is good.</summary>
    private async Task<ReplacedProfile?> UntilOutOfGameAsync(SignedIn friend, ProfileRequest request, Func<Task<ReplacedProfile?>> move, CancellationToken cancellation)
    {
        while (true)
        {
            Status = "Allowed. Moving your profile…";
            try
            {
                return await move();
            }
            catch (ProfileTransferException exception) when (exception.InGame)
            {
                Status = "Allowed, but your account is in the game. Close Fortnite: it goes on by itself, up to two minutes later.";
                await Delay(PollEvery, cancellation);
                if ((await LookAsync(friend, request, cancellation)).State != ProfileRequestState.Allowed)
                {
                    throw new ProfileTransferException("Your friend's yes ran out while your game was open. Nothing was changed; ask again.");
                }
            }
        }
    }

    private async Task<ReplacedProfile?> RetrieveNowAsync(SignedIn friend, SignedIn own, ProfileRequest request, CancellationToken cancellation)
    {
        // The request is good for one profile, so the own side has to be ready first.
        if ((await BackendProfileTransfer.OwnAsync(_http, own.Backend, own.Token, cancellation)).InGame)
        {
            throw new ProfileTransferException("In the game", "errors.com.epicgames.core.profile_transfer.in_game");
        }

        var profile = await BackendProfileTransfer.FetchAsync(_http, friend.Backend, friend.Token, request, cancellation);
        try
        {
            // From here it is all on this PC: a Cancel no longer stops it halfway.
            return await BackendProfileTransfer.ReplaceOwnAsync(_http, own.Backend, own.Token, profile, CancellationToken.None);
        }
        catch (ProfileTransferException exception) when (exception.InGame || exception.StatusCode is 0 or 401)
        {
            (_fetched, CanFinish) = (profile, true);
            Fail($"Your profile is here, but your own backend couldn't take it yet: {exception.Message} Then press Finish. Closing the launcher loses it.");
            return null;
        }
    }

    private async Task<ReplacedProfile?> ImportNowAsync(SignedIn friend, SignedIn own, ProfileRequest request, CancellationToken cancellation)
    {
        var profile = await BackendProfileTransfer.ReadOwnAsync(_http, own.Backend, own.Token, cancellation);
        try
        {
            return await BackendProfileTransfer.SendAsync(_http, friend.Backend, friend.Token, request, profile, cancellation);
        }
        catch (OperationCanceledException)
        {
            // The friend's backend replaces the profile once it has all of it, whether or not anyone still waits for its answer.
            throw new ProfileTransferException("Cancelled while your profile was being sent. If all of it had arrived, it has replaced the one on your friend's backend, and your friend can put the old one back in their admin panel.");
        }
        catch (ProfileTransferException exception) when (exception.StatusCode == 0)
        {
            // No answer: the connection was lost, or it took longer than BackendProfileTransfer.RequestTimeout. The same goes for it.
            throw new ProfileTransferException($"{exception.Message} If all of your profile had arrived by then, it has replaced the one on your friend's backend: look there before you try again. Your friend can put the old one back in their admin panel.");
        }
    }

    private void Finished(ReplacedProfile done, ProfileTransferKind kind)
    {
        var leftOut = done.LeftOut switch
        {
            0 => "",
            1 => " One thing that backend doesn't know was left out.",
            _ => $" {done.LeftOut} things that backend doesn't know were left out.",
        };
        Status = $"Done. {(kind == ProfileTransferKind.Retrieve ? "Your profile is on your own backend" : "Your profile is on your friend's backend")}{(done.Summary is { } summary ? $": {summary}" : "")}.{leftOut}";
        _toast("Your profile was moved", "GoodBrush");
        _log($"Move profile: done ({done.LeftOut} left out)");
    }

    private async Task WithdrawAsync(SignedIn friend, ProfileRequest request)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await BackendProfileTransfer.WithdrawAsync(_http, friend.Backend, friend.Token, request, limit.Token);
        }
        catch (Exception exception) when (exception is ProfileTransferException or OperationCanceledException)
        {
            // It runs out by itself.
        }
    }

    private async Task DoAsync(string status, Func<CancellationToken, Task> work)
    {
        if (Busy)
        {
            return;
        }

        using var running = _running = new CancellationTokenSource();
        Busy = true;
        (Error, Status) = ("", status);
        try
        {
            await work(running.Token);
        }
        catch (ProfileTransferException exception)
        {
            Fail(exception.Message);
        }
        catch (OperationCanceledException)
        {
            Status = "";
        }
        finally
        {
            _running = null;
            Busy = false;
        }
    }

    /// <summary>Snapshot only (<c>--snapshot-hosting</c>): the page while it waits for a friend's yes, with a player's request and a backup.</summary>
    internal void ShowPreview()
    {
        (FriendAddress, FriendAccount, OwnAccount) = ("203.0.113.7", "Player", "Player");
        var summary = new ProfileSummary(31, 23, 4200, 57);
        OwnText = $"{summary}";
        Requests.Add(new HostedRequestRowViewModel(new HostedProfileRequest("1", ProfileTransferKind.Retrieve, true, "Friend", "203.0.113.20", true, DateTimeOffset.Now.AddMinutes(28)), (_, _) => Task.CompletedTask));
        WaitingRequests = 1;
        Backups.Add(new ProfileBackupRowViewModel(new ProfileBackup("1", DateTimeOffset.Now.AddDays(-1), false, summary), _ => Task.CompletedTask));
        HasBackups = true;
        Status = "Waiting for your friend to allow it.";
        Code = "123 456";
        Busy = true;
    }

    /// <summary>Another account or password was typed for the player's own backend.</summary>
    internal Task OwnAccountEditedAsync() => Busy ? Task.CompletedTask : ShowOwnAsync();

    /// <summary>The player's account and backups on their own backend. Quiet: what is wrong here is told when it matters.</summary>
    internal async Task ShowOwnAsync()
    {
        OwnMissing = _own() is null;
        if (_own() is not { } own)
        {
            Backups.Clear();
            HasBackups = false;
            OwnText = NoOwnBackend;
            return;
        }

        if (OwnAccount.Trim().Length == 0)
        {
            OwnText = "Enter your account's name to see it.";
            return;
        }

        try
        {
            var signedIn = await SignInAsync(own, OwnAccount, OwnPassword, "your account", CancellationToken.None);
            Show(await BackendProfileTransfer.OwnAsync(_http, own, signedIn.Token));
        }
        catch (ProfileTransferException exception)
        {
            Backups.Clear();
            HasBackups = false;
            OwnText = exception.StatusCode == 404 ? "Your own Core-Backend is too old to move profiles. Update it in Settings → Backend." : exception.Message;
        }
    }

    private void Show(OwnProfile own)
    {
        OwnText = own.Summary is { } summary ? $"{own.Account} has {summary}{(own.InGame ? ". In the game now" : "")}" : $"{own.Account} has no progress here yet";
        Backups.Clear();
        HasBackups = own.Backups.Count > 0;
        foreach (var backup in own.Backups)
        {
            Backups.Add(new ProfileBackupRowViewModel(backup, RestoreAsync));
        }
    }

    private void ShowHosted(IReadOnlyList<HostedProfileRequest> requests)
    {
        // A row being answered keeps what was typed in it.
        for (var index = Requests.Count - 1; index >= 0; --index)
        {
            if (requests.FirstOrDefault(request => request.Id == Requests[index].Id) is not { } request || request.Waiting != Requests[index].Waiting)
            {
                Requests.RemoveAt(index);
            }
        }

        foreach (var request in requests.Where(request => Requests.All(row => row.Id != request.Id)))
        {
            Requests.Add(new HostedRequestRowViewModel(request, AnswerAsync));
            if (request.Waiting && _announced.Add(request.Id))
            {
                _toast($"{request.DisplayName} asks to move their profile: see Move profile", "BusyBrush");
            }
        }

        WaitingRequests = Requests.Count(row => row.Waiting);
    }

    private string NoOwnBackend => _settings().Backend.UseRemote
        ? "Your own backend isn't running while you play on a friend's."
        : "Your own backend isn't running yet. Home says when it is.";

    private BackendEndpoint OwnBackend() => _own() ?? throw new ProfileTransferException(NoOwnBackend);

    private sealed record SignedIn(BackendEndpoint Backend, string Token);

    private async Task<SignedIn> SignInAsync(BackendEndpoint backend, string account, string password, string what, CancellationToken cancellation)
    {
        var name = account.Trim();
        if (name.Length == 0)
        {
            throw new ProfileTransferException($"Enter the name of {what}.");
        }

        // Without a password the game signs in with Core's own, so this does too.
        var secret = password.Trim() is { Length: > 0 } typed ? typed : LaunchArguments.Password;
        var result = await BackendAuthClient.SignInAsync(_http, backend, name, secret, cancellation);
        return result is { Result.Succeeded: true, AccessToken: { } token }
            ? new SignedIn(backend, token)
            : throw new ProfileTransferException($"Couldn't sign in to {what}: {result.Result.ErrorMessage ?? $"{backend} didn't answer"}");
    }

    private void Fail(string message)
    {
        (Status, Error) = ("", message);
        _toast(message, "BadBrush");
        _log($"Move profile: {message}");
    }
}

/// <summary>A backup of the player's profile on their own backend.</summary>
public sealed partial class ProfileBackupRowViewModel(ProfileBackup backup, Func<ProfileBackupRowViewModel, Task> restore)
{
    public string Id => backup.Id;

    public string When { get; } = backup.Created.ToLocalTime().ToString("d MMMM yyyy, HH:mm", System.Globalization.CultureInfo.CurrentCulture);

    public string Why => backup.Restored ? "Before a backup was put back" : "Before a moved profile replaced it";

    public string Details => backup.Summary?.ToString() ?? "";

    [RelayCommand]
    private Task Restore() => restore(this);
}

/// <summary>A player's request on this PC's backend.</summary>
public sealed partial class HostedRequestRowViewModel(HostedProfileRequest request, Func<HostedRequestRowViewModel, bool, Task> answer) : ObservableObject
{
    public string Id => request.Id;

    public bool Waiting => request.Waiting;

    public string DisplayName => request.DisplayName;

    public string Title => request.Kind == ProfileTransferKind.Retrieve
        ? $"{request.DisplayName} wants to copy their profile from your backend to their own"
        : $"{request.DisplayName} wants to replace their profile on your backend with the one from their own";

    public string Details => request.Waiting
        ? $"From {request.Address} · waits until {request.ExpiresAt.ToLocalTime():HH:mm}"
        : $"From {request.Address} · allowed, and good until {request.ExpiresAt.ToLocalTime():HH:mm}";

    public bool NeedsCode => request.NeedsCode;

    [ObservableProperty]
    public partial string Code { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; set; } = "";

    public bool HasError => Error.Length > 0;

    [RelayCommand]
    private Task Allow() => answer(this, true);

    [RelayCommand]
    private Task Refuse() => answer(this, false);
}
