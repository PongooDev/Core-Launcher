using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Core.Launcher;

/// <summary>The talk with Corey. A first version of the page: questions in, answers out.</summary>
public partial class AskCoreyPage : UserControl
{
    private LauncherParts? _parts;

    public AskCoreyPage() => InitializeComponent();

    public void Attach(LauncherParts parts)
    {
        _parts = parts;
        Picks.ItemsSource = parts.Help.Suggestions;
    }

    public async Task AskAsync(string question)
    {
        if (_parts is null || question.Trim().Length == 0)
        {
            return;
        }

        Add(question.Trim(), mine: true);
        var answer = await _parts.Help.AskAsync(question.Trim(), CancellationToken.None);
        Add(answer.Text, mine: false);
        Scroller.ScrollToEnd();
    }

    private void Add(string text, bool mine)
    {
        var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14 };
        var line = new Border { Child = words, Padding = new Thickness(14, 9, 14, 10), Margin = new Thickness(0, 0, 0, 8), CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left };
        line.SetResourceReference(Border.BackgroundProperty, mine ? "RaisedBrush" : "PanelBrush");
        Talk.Children.Add(line);
    }

    private async void OnAsk(object sender, RoutedEventArgs e) => await SendAsync();

    private async void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await SendAsync();
        }
    }

    private async void OnPick(object sender, RoutedEventArgs e) => await AskAsync((string)((Button)sender).DataContext);

    private Task SendAsync()
    {
        var question = Question.Text;
        Question.Clear();
        return AskAsync(question);
    }
}
