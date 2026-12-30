using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>The talk with Corey: questions in, answers and their buttons out. What he says is <see cref="IHelp"/>'s business.</summary>
public partial class AskCoreyPage : UserControl
{
    /// <summary>Lines kept on screen; the oldest go first.</summary>
    private const int MaxLines = 80;

    /// <summary>His face in the first cell of corey.png (SPRITES: he is about 23 pixels wide around the middle, feet at 54).</summary>
    private static readonly Int32Rect Face = new(18, 28, 28, 28);

    private LauncherParts? _parts;
    private BitmapSource? _face;
    private Panel? _check;
    private bool _asking;

    public AskCoreyPage()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Welcome();
                Dispatcher.BeginInvoke(() => Question.Focus(), System.Windows.Threading.DispatcherPriority.Input);
            }
        };
    }

    public void Attach(LauncherParts parts)
    {
        _parts = parts;
        Welcome();
        parts.Help.Opened += question =>
        {
            if (DataContext is MainViewModel model)
            {
                model.CurrentPage = LauncherPage.Corey;
            }

            _ = AskAsync(question);
        };
    }

    public async Task AskAsync(string question)
    {
        if (_parts is null || _asking || question.Trim().Length == 0)
        {
            return;
        }

        await TalkAsync(question.Trim(), () => _parts.Help.AskAsync(question.Trim(), CancellationToken.None));
    }

    private void Welcome()
    {
        if (_parts is null)
        {
            return;
        }

        Picks.ItemsSource = _parts.Help.Suggestions;
        if (Talk.Children.Count == 0)
        {
            Show(new HelpAnswer("Ask me anything about the launcher or the admin panel. Typos are fine, I've seen worse.", []));
        }
    }

    /// <summary>One turn: what the player said or clicked, then his answer.</summary>
    private async Task TalkAsync(string said, Func<Task<HelpAnswer>> answer)
    {
        _asking = true;
        try
        {
            RemoveCheck();
            Add(Bubble(said, mine: true));
            Show(await answer());
        }
        catch (Exception exception)
        {
            (DataContext as MainViewModel)?.Host.Log.Write($"Ask Corey: {exception}");
            Show(new HelpAnswer("That went wrong, and I don't know why. Try it once more?", []));
        }
        finally
        {
            _asking = false;
            Picks.ItemsSource = _parts?.Help.Suggestions;
        }
    }

    private void Show(HelpAnswer answer)
    {
        var text = new StackPanel();
        text.Children.Add(Bubble(answer.Text, mine: false));
        if (answer.Actions.Count > 0)
        {
            var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            foreach (var action in answer.Actions)
            {
                buttons.Children.Add(Button(action.Label, null, () => action.Reply is { } reply ? TalkAsync(action.Label, reply) : action.Run()));
            }

            text.Children.Add(buttons);
        }

        if (answer.Check)
        {
            _check = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var question = new TextBlock { Text = "Did that help?", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) };
            question.SetResourceReference(StyleProperty, "Subtle");
            _check.Children.Add(question);
            _check.Children.Add(Button("Yes", "GhostButton", () => AskAsync("Yes")));
            _check.Children.Add(Button("No", "GhostButton", () => AskAsync("No")));
            text.Children.Add(_check);
        }

        var line = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var face = new Image { Source = FaceImage(), Width = 56, Height = 56, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.NearestNeighbor);
        DockPanel.SetDock(face, Dock.Left);
        line.Children.Add(face);
        line.Children.Add(text);
        Add(line);
    }

    /// <summary>Only the newest answer asks whether it helped.</summary>
    private void RemoveCheck()
    {
        (_check?.Parent as Panel)?.Children.Remove(_check);
        _check = null;
    }

    private void Add(UIElement line)
    {
        Talk.Children.Add(line);
        while (Talk.Children.Count > MaxLines)
        {
            Talk.Children.RemoveAt(0);
        }

        Dispatcher.BeginInvoke(Scroller.ScrollToEnd, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static Border Bubble(string text, bool mine)
    {
        var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21 };
        var bubble = new Border
        {
            Child = words,
            Padding = new Thickness(14, 8, 14, 9),
            Margin = new Thickness(mine ? 66 : 0, 0, 0, 8),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        };
        bubble.SetResourceReference(Border.BackgroundProperty, mine ? "AccentSoftBrush" : "PanelBrush");
        return bubble;
    }

    private static Button Button(string label, string? style, Func<Task> click)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 6) };
        if (style is not null)
        {
            button.SetResourceReference(StyleProperty, style);
        }

        button.Click += async (_, _) => await click();
        return button;
    }

    private BitmapSource FaceImage() =>
        _face ??= new CroppedBitmap(new BitmapImage(new Uri("pack://application:,,,/CoreLauncher;component/Assets/Corey/corey.png")), Face);

    private async void OnAsk(object sender, RoutedEventArgs e) => await SendAsync();

    private async void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await SendAsync();
        }
    }

    private async void OnPick(object sender, RoutedEventArgs e) => await AskAsync((string)((Button)sender).DataContext);

    private async void OnQuiz(object sender, RoutedEventArgs e) => await AskAsync("Quiz me");

    private Task SendAsync()
    {
        if (_asking)
        {
            return Task.CompletedTask;
        }

        var question = Question.Text;
        Question.Clear();
        return AskAsync(question);
    }
}
