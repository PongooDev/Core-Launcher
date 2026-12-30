using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Core.Launcher;

/// <summary>Who you play as, in the top bar: name, password and the way to a new account, saved as the panel closes.</summary>
public partial class AccountButton : UserControl
{
    public AccountButton()
    {
        InitializeComponent();
        // Its right edge under the button's, whatever the name's length.
        Panel.CustomPopupPlacementCallback = (popup, target, _) => [new CustomPopupPlacement(new Point(target.Width - popup.Width, target.Height + 6), PopupPrimaryAxis.Horizontal)];
        Panel.Closed += (_, _) => Save();
        Sheet.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Escape)
            {
                Panel.IsOpen = false;
                Open.Focus();
                e.Handled = true;
            }
        };
    }

    /// <summary>The panel itself, drawn in the pictures of the pages.</summary>
    internal FrameworkElement Contents => Sheet;

    public void Show()
    {
        if (DataContext is not MainViewModel model)
        {
            return;
        }

        if (Password.Password != model.Password)
        {
            Password.Password = model.Password;
        }

        Panel.IsOpen = true;
        PlayerName.Focus();
    }

    private void OnOpen(object sender, RoutedEventArgs e) => Show();

    private void Save()
    {
        if (DataContext is MainViewModel model)
        {
            model.SavePlayerNameCommand.Execute(null);
            // It clears the message, which may be the name's.
            if (model.Message.Length == 0)
            {
                model.SavePasswordCommand.Execute(null);
            }
        }
    }

    private void OnPlayerNameLostFocus(object sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.SavePlayerNameCommand.Execute(null);

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel model)
        {
            model.Password = Password.Password;
        }
    }

    private void OnPasswordLostFocus(object sender, RoutedEventArgs e) => (DataContext as MainViewModel)?.SavePasswordCommand.Execute(null);
}
