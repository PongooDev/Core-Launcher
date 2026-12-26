using System.Windows.Controls;
using System.Windows.Input;

namespace Core.Launcher;

public partial class LogsPage : UserControl
{
    public LogsPage()
    {
        InitializeComponent();
    }

    private void OnCommandKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel model)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter when model.SendServerCommandCommand.CanExecute(null):
                model.SendServerCommandCommand.Execute(null);
                break;
            case Key.Up:
                model.RecallCommand(-1);
                CommandBox.CaretIndex = CommandBox.Text.Length;
                break;
            case Key.Down:
                model.RecallCommand(1);
                CommandBox.CaretIndex = CommandBox.Text.Length;
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
