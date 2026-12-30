using System.Windows;
using System.Windows.Threading;
using Core.Launcher.Hosting.Settings;
using Microsoft.Win32;

namespace Core.Launcher;

public partial class SetupWindow : Window
{
    public SetupWindow(SetupViewModel model)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DarkTitleBar.Apply(this);
        var theme = GradientTheme.Of(new LookSettings());
        Themes.Apply(theme);
        Storm.Source = StormPainter.Paint(theme);
        // Maximized, a window with its own title bar reaches over the screen's edges by the resize frame.
        StateChanged += (_, _) => Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : default;
        CoreyPlace.Children.Add(new WavingCorey());
        DataContext = model;
        // The parts being installed come up under the fold when a friend's fields are open.
        model.Steps.CollectionChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Scroll.ScrollToEnd);
        model.PickFolder = PickFolder;
        model.AskReport = report => new ReportPrompt(report) { Owner = this }.ShowDialog();
        model.Finished += () => DialogResult = true;
        Loaded += (_, _) =>
        {
            if (model.Password.Length > 0)
            {
                SetupPassword.Password = model.Password;
            }
        };
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SetupViewModel vm)
        {
            vm.Password = SetupPassword.Password;
        }
    }

    private string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }
}
