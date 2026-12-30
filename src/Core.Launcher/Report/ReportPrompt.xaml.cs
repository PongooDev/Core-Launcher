using System.Windows;

namespace Core.Launcher;

public partial class ReportPrompt : DialogWindow
{
    public ReportPrompt(ReportViewModel report)
    {
        InitializeComponent();
        DataContext = report;
        Loaded += (_, _) =>
        {
            if (report.About is null)
            {
                First.Focus();
            }
            else
            {
                Said.Focus();
                Said.CaretIndex = Said.Text.Length;
            }
        };
    }

    private void OnDone(object sender, RoutedEventArgs e) => Close();
}
