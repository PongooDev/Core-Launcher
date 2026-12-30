using System.Windows;
using System.Windows.Controls;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>What's new in this version. Takes no room until <see cref="ShowUnseen"/> finds something, and never comes twice.</summary>
public partial class NewsPanel : UserControl
{
    public NewsPanel() => InitializeComponent();

    /// <summary>Shows what the player hasn't seen yet, if there is any. Call it once the window is up and no intro or tour runs.</summary>
    /// <returns>False when there was nothing to show.</returns>
    public bool ShowUnseen(LookStore look, Version running)
    {
        if (News.Unseen(look, running) is not { } news)
        {
            return false;
        }

        Show(news);
        // Seen as soon as it is on screen: a launcher closed without a click on OK doesn't show it again.
        News.Seen(look, running);
        return true;
    }

    internal void Show(News news)
    {
        Heading.Text = $"New in {(news.Version.Build > 0 ? news.Version.ToString(3) : news.Version.ToString(2))}";
        Lines.ItemsSource = news.Lines;
        Visibility = Visibility.Visible;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Visibility = Visibility.Collapsed;
}
