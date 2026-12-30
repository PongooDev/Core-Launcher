using System.Windows;
using System.Windows.Controls;

namespace Core.Launcher;

/// <summary>Three numbers for a corner of a page. Its DataContext is <see cref="MainViewModel.Stats"/>; it reads them when it comes into view.</summary>
public partial class StatsCard : UserControl
{
    public StatsCard()
    {
        InitializeComponent();
        IsVisibleChanged += OnVisible;
    }

    private async void OnVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible && DataContext is StatsViewModel stats)
        {
            await stats.RefreshAsync();
        }
    }
}
