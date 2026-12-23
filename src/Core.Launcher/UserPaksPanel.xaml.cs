using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Core.Launcher;

/// <summary>Settings → Builds → Your paks: the selected build's <see cref="UserPaksViewModel"/>.</summary>
public partial class UserPaksPanel : UserControl
{
    public UserPaksPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is UserPaksViewModel model)
            {
                model.PickFiles = PickFiles;
            }
        };
    }

    private IReadOnlyList<string> PickFiles()
    {
        var dialog = new OpenFileDialog { Title = "Pick the .pak files to add", Filter = "Pak files (*.pak)|*.pak", Multiselect = true };
        return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FileNames : [];
    }
}
