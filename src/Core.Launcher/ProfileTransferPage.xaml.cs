using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Core.Launcher;

public partial class ProfileTransferPage : UserControl
{
    public ProfileTransferPage()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged old)
            {
                old.PropertyChanged -= OnModelChanged;
            }

            if (e.NewValue is INotifyPropertyChanged model)
            {
                model.PropertyChanged += OnModelChanged;
            }

            ShowPasswords();
        };
    }

    /// <summary>The account names are filled in from Home when the page opens, each with its password.</summary>
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ProfileTransferViewModel.PasswordsFilled))
        {
            ShowPasswords();
        }
    }

    private void ShowPasswords()
    {
        if (DataContext is ProfileTransferViewModel model)
        {
            (FriendPassword.Password, OwnPassword.Password) = (model.FriendPassword, model.OwnPassword);
        }
    }

    private void OnFriendPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is ProfileTransferViewModel model)
        {
            model.FriendPassword = FriendPassword.Password;
        }
    }

    private void OnOwnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is ProfileTransferViewModel model)
        {
            model.OwnPassword = OwnPassword.Password;
        }
    }

    private void OnOwnAccountChanged(object sender, RoutedEventArgs e) => _ = (DataContext as ProfileTransferViewModel)?.OwnAccountEditedAsync();
}
