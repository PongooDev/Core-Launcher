using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Core.Launcher;

/// <summary>A question to Corey from Home. The answer comes on his own page.</summary>
public partial class AskBox : UserControl
{
    /// <summary>Its height with and without the row of questions to pick, and the air over it.</summary>
    private const double Whole = 158;
    private const double Small = 110;

    public AskBox()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => Suggest();
        DataContextChanged += (_, _) => Suggest();
    }

    /// <summary>With Corey switched off it is plain help, as in the menu.</summary>
    public void NameIt(bool his) => (Heading.Text, Face.Kind) = his ? ("Stuck? Ask Corey", "Corey") : ("Stuck? Ask here", "Ask");

    /// <summary>Takes <paramref name="room"/> units of height, or hides.</summary>
    public void Fit(double room)
    {
        Visibility = room >= Small ? Visibility.Visible : Visibility.Collapsed;
        Picks.Visibility = room >= Whole ? Visibility.Visible : Visibility.Collapsed;
    }

    private IHelp? Help => (DataContext as MainViewModel)?.Parts?.Help;

    private void Suggest()
    {
        Picks.Children.Clear();
        foreach (var question in Help?.Suggestions ?? [])
        {
            var button = new Button { Content = question, Margin = new Thickness(0, 0, 8, 8) };
            button.Click += (_, _) => Help?.Open(question);
            Picks.Children.Add(button);
        }
    }

    private void OnTyped(object sender, TextChangedEventArgs e) => Hint.Visibility = Question.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnAsk(sender, e);
        }
    }

    private void OnAsk(object sender, RoutedEventArgs e)
    {
        var question = Question.Text;
        Question.Clear();
        Help?.Open(question);
    }
}
