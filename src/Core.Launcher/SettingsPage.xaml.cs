using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Core.Launcher;

public partial class SettingsPage : UserControl
{
    public SettingsPage()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is SettingsViewModel model)
            {
                model.PickFolder = PickFolder;
                RemoteAdminPassword.Clear();
                model.RemoteAdmin.PropertyChanged += (_, changed) =>
                {
                    // Set, so the box empties with it.
                    if (changed.PropertyName == nameof(RemoteAdminViewModel.Password) && model.RemoteAdmin.Password.Length == 0)
                    {
                        RemoteAdminPassword.Clear();
                    }
                };
            }
        };
    }

    private void OnRemoteAdminPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel model)
        {
            model.RemoteAdmin.Password = RemoteAdminPassword.Password;
        }
    }

    private string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FolderName : null;
    }
}
