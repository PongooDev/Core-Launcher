using System.Collections.ObjectModel;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting.Backend;

namespace Core.Launcher;

/// <summary>
/// Settings → Backend, Remote admin panel: on or off, the password the host gives out, and what it may change. It is the
/// running backend's, so a change counts at once and isn't part of the page's Save.
/// </summary>
public sealed partial class RemoteAdminViewModel(HttpClient http, Func<BackendEndpoint?> ownBackend) : ObservableObject
{
    private bool _showing;
    private BackendEndpoint? _asked;

    /// <summary>Typed into the page's password box; dropped once it is set.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetPasswordCommand))]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    [NotifyPropertyChangedFor(nameof(CanTurnOn))]
    [NotifyCanExecuteChangedFor(nameof(SetPasswordCommand))]
    public partial bool Busy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    [NotifyPropertyChangedFor(nameof(CanTurnOn))]
    [NotifyCanExecuteChangedFor(nameof(SetPasswordCommand))]
    public partial bool Available { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTurnOn))]
    [NotifyPropertyChangedFor(nameof(PasswordButton))]
    public partial bool HasPassword { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTurnOn))]
    public partial bool On { get; set; }

    [ObservableProperty]
    public partial RemoteAdminRole? Role { get; set; }

    [ObservableProperty]
    public partial string Message { get; set; } = "Checking…";

    [ObservableProperty]
    public partial bool Failed { get; set; }

    public ObservableCollection<RemoteAdminRole> Roles { get; } = [];

    public bool CanChange => Available && !Busy;

    /// <summary>On without this password (a sign-in made in the admin panel opens it too), it can still be turned off.</summary>
    public bool CanTurnOn => CanChange && (HasPassword || On);

    public string PasswordButton => HasPassword ? "Change password" : "Set password";

    partial void OnOnChanged(bool value)
    {
        if (!_showing)
        {
            _ = RunAsync(backend => BackendRemoteAdmin.ChangeAsync(http, backend, on: value));
        }
    }

    partial void OnRoleChanged(RemoteAdminRole? value)
    {
        if (!_showing && value is not null)
        {
            _ = RunAsync(backend => BackendRemoteAdmin.ChangeAsync(http, backend, role: value.Id));
        }
    }

    [RelayCommand]
    public Task RefreshAsync() => RunAsync(backend => BackendRemoteAdmin.ReadAsync(http, backend));

    /// <summary>Asks again once the own backend has started, stopped or moved to another port since the last answer.</summary>
    public void FollowBackend()
    {
        if (!Busy && ownBackend() != _asked)
        {
            _ = RefreshAsync();
        }
    }

    private bool CanSetPassword => CanChange && Password.Length >= BackendRemoteAdmin.MinPasswordLength;

    [RelayCommand(CanExecute = nameof(CanSetPassword))]
    private async Task SetPasswordAsync()
    {
        var password = Password;
        if (await RunAsync(backend => BackendRemoteAdmin.ChangeAsync(http, backend, password: password, role: Role?.Id)))
        {
            Password = "";
        }
    }

    private async Task<bool> RunAsync(Func<BackendEndpoint, Task<RemoteAdminState>> work)
    {
        var own = ownBackend();
        _asked = own;
        if (own is null)
        {
            Available = false;
            Failed = false;
            Message = "Start your own backend to change this.";
            return false;
        }

        Busy = true;
        try
        {
            Show(await work(own));
            return true;
        }
        catch (RemoteAdminException exception)
        {
            Failed = true;
            Message = exception.Message;
            // The switch goes back to what the backend has.
            try
            {
                Show(await BackendRemoteAdmin.ReadAsync(http, own), keepMessage: true);
            }
            catch (RemoteAdminException)
            {
                Available = false;
            }

            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    internal void Show(RemoteAdminState state, bool keepMessage = false)
    {
        _showing = true;
        try
        {
            Roles.Clear();
            foreach (var role in state.Roles)
            {
                Roles.Add(role);
            }

            Role = Roles.FirstOrDefault(role => role.Id == state.Role);
            On = state.On;
            HasPassword = state.HasPassword;
            Available = true;
        }
        finally
        {
            _showing = false;
        }

        if (!keepMessage)
        {
            Failed = false;
            Message = Describe(state);
        }
    }

    internal static string Describe(RemoteAdminState state) =>
        !state.On ? (state.HasPassword ? "Off: the admin panel only opens on this PC." : "Off. Set a password first, then turn it on.")
        : !state.RemoteAccess ? "On, but nobody can reach it yet: turn on remote access in the admin panel (Friends)."
        : state.Addresses.Count == 0 ? "On. Visitors open your address with /admin after it."
        : $"On. Visitors open {string.Join(" or ", state.Addresses)} and {(state.HasPassword ? "enter the password" : "sign in with a name made in the admin panel")}.";
}
