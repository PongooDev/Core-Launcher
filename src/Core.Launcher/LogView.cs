using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Core.Launcher.Hosting.Logging;

namespace Core.Launcher;

/// <summary>A read-only, selectable view of one log channel that follows new lines while scrolled to the bottom, and can show only lines matching a filter.</summary>
public sealed class LogView : ContentControl
{
    private const int MaxCharacters = 1_000_000;

    public static readonly DependencyProperty ChannelProperty =
        DependencyProperty.Register(nameof(Channel), typeof(LogChannel), typeof(LogView), new PropertyMetadata(null, (view, e) => ((LogView)view).Attach((LogChannel?)e.OldValue, (LogChannel?)e.NewValue)));

    public static readonly DependencyProperty FilterProperty =
        DependencyProperty.Register(nameof(Filter), typeof(string), typeof(LogView), new PropertyMetadata("", (view, e) => ((LogView)view).OnFilterChanged((string?)e.NewValue ?? "")));

    public static readonly DependencyProperty WrapProperty =
        DependencyProperty.Register(nameof(Wrap), typeof(bool), typeof(LogView), new PropertyMetadata(false, (view, _) => ((LogView)view).ApplyWrap()));

    /// <summary>
    /// The filter as a plain field: lines arrive on the log's own thread (a server pool timer, the backend's pipe), and
    /// reading the dependency property there throws "calling thread cannot access this object" and takes the app down.
    /// </summary>
    private volatile string _filter = "";

    private readonly TextBox _text;
    private readonly TextBlock _empty;
    private readonly Button _jump;
    private readonly StringBuilder _pending = new();
    private readonly Lock _gate = new();
    private readonly DispatcherTimer _flush;

    /// <summary>
    /// The view isn't on screen (another page, or the window minimized): lines aren't buffered or drawn, and the view is
    /// drawn again from the channel's kept lines when it comes back. Drawing a busy server's lines into a hidden text box
    /// cost the launcher CPU all match long. Set on the UI thread, read on the log's.
    /// </summary>
    private volatile bool _paused;

    /// <summary>The text box's length: its Text getter builds the whole (up to 1 MB) string on every read.</summary>
    private int _shownLength;

    private Window? _window;

    public LogView()
    {
        _text = new TextBox
        {
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            FontFamily = new FontFamily("Cascadia Mono, JetBrains Mono, Consolas"),
            FontSize = 12,
            Padding = new Thickness(10, 8, 10, 8),
            TextWrapping = TextWrapping.NoWrap,
            // Stretch, not Top: the template sizes the scrolling host from this, and a Top host never scrolls.
            VerticalContentAlignment = VerticalAlignment.Stretch,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _empty = new TextBlock
        {
            FontSize = 12,
            Margin = new Thickness(12, 10, 12, 10),
            TextWrapping = TextWrapping.Wrap,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        _empty.SetResourceReference(TextBlock.ForegroundProperty, "SubtleBrush");

        // A solid chip, not the transparent ghost style: it sits over log text, and a see-through label reads as
        // text-on-text. Focusable false keeps PageUp/PageDown working in the log after a click, and the margins clear
        // both scroll bars.
        _jump = new Button
        {
            Content = "Jump to newest",
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 22, 22),
            Padding = new Thickness(10, 4, 10, 4),
            FontSize = 11,
            Focusable = false,
            IsTabStop = false,
            Visibility = Visibility.Collapsed,
            ToolTip = "Scroll back to the newest lines",
        };
        _jump.Click += (_, _) => JumpToNewest();

        // The hint sits over the (empty) text box, so a fresh or over-filtered log says why it is blank; the jump
        // button appears over the last lines once the reader scrolls up from the end.
        var host = new Grid();
        host.Children.Add(_text);
        host.Children.Add(_empty);
        host.Children.Add(_jump);
        Content = host;
        _text.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => UpdateJump()));
        _flush = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => Flush(), Dispatcher);
        _flush.Start();
        IsVisibleChanged += (_, _) => UpdatePaused();
        Loaded += (_, _) => Watch(Window.GetWindow(this));
        Unloaded += (_, _) => Watch(null);
    }

    private void Watch(Window? window)
    {
        if (_window is not null)
        {
            _window.StateChanged -= OnWindowStateChanged;
        }

        _window = window;
        if (_window is not null)
        {
            _window.StateChanged += OnWindowStateChanged;
        }

        UpdatePaused();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdatePaused();

    private void UpdatePaused()
    {
        var paused = !IsVisible || _window?.WindowState == WindowState.Minimized;
        if (paused == _paused)
        {
            return;
        }

        _paused = paused;
        if (paused)
        {
            _flush.Stop();
            lock (_gate)
            {
                _pending.Clear();
            }
        }
        else
        {
            Rebuild();
            _flush.Start();
        }
    }

    public LogChannel? Channel
    {
        get => (LogChannel?)GetValue(ChannelProperty);
        set => SetValue(ChannelProperty, value);
    }

    /// <summary>Text a line must contain to be shown; empty shows everything.</summary>
    public string Filter
    {
        get => (string)GetValue(FilterProperty);
        set => SetValue(FilterProperty, value);
    }

    /// <summary>Long lines wrap instead of scrolling sideways.</summary>
    public bool Wrap
    {
        get => (bool)GetValue(WrapProperty);
        set => SetValue(WrapProperty, value);
    }

    private void ApplyWrap()
    {
        _text.TextWrapping = Wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        _text.HorizontalScrollBarVisibility = Wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
    }

    /// <summary>The text the view is showing; for the tests that prove the filter and its threading.</summary>
    internal string ShownText => _text.Text;

    /// <summary>The hint shown while the box is blank; "Nothing in this log yet" or "No lines match …".</summary>
    internal string EmptyText => _empty.Text;

    internal bool EmptyShown => _empty.Visibility == Visibility.Visible;

    /// <summary>"Jump to newest" is offered while the reader is scrolled up from the end of a non-empty log.</summary>
    internal bool JumpShown => _jump.Visibility == Visibility.Visible;

    /// <summary>Whether the box is showing its last line; a few pixels of slack for rounding.</summary>
    internal static bool AtEnd(double offset, double viewport, double extent) => offset + viewport >= extent - 8;

    private void JumpToNewest()
    {
        _text.ScrollToEnd();
        UpdateJump();
    }

    /// <summary>Applies buffered lines now instead of waiting for the timer; call from the UI thread.</summary>
    internal void FlushNow() => Flush();

    private void Attach(LogChannel? previous, LogChannel? channel)
    {
        if (previous is not null)
        {
            previous.LineWritten -= OnLine;
        }

        lock (_gate)
        {
            _pending.Clear();
        }

        Rebuild();
        if (channel is not null)
        {
            channel.LineWritten += OnLine;
        }
    }

    /// <summary>Draws the channel again from its kept lines, so the filter applies to what is already there.</summary>
    private void Rebuild()
    {
        lock (_gate)
        {
            _pending.Clear();
        }

        var kept = Channel is { } channel ? channel.Snapshot().Where(Matches).ToArray() : [];
        var text = kept.Length == 0 ? "" : string.Join(Environment.NewLine, kept) + Environment.NewLine;
        _text.Text = text;
        _shownLength = text.Length;
        _text.ScrollToEnd();
        UpdateEmpty();
        UpdateJump();
    }

    private void UpdateJump() =>
        _jump.Visibility = _shownLength > 0 && !AtEnd(_text.VerticalOffset, _text.ViewportHeight, _text.ExtentHeight)
            ? Visibility.Visible
            : Visibility.Collapsed;

    private void UpdateEmpty()
    {
        var blank = _shownLength == 0;
        _empty.Text = !blank ? ""
            : Channel is null ? ""
            : _filter.Length > 0 ? $"No lines match \u201C{_filter}\u201D."
            : "Nothing in this log yet.";
        _empty.Visibility = blank && _empty.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnFilterChanged(string filter)
    {
        _filter = filter;
        Rebuild();
    }

    /// <summary>The filter rule, shared with Copy so the clipboard and the pane can't disagree.</summary>
    public static bool Matches(string line, string filter) => filter.Length == 0 || line.Contains(filter, StringComparison.OrdinalIgnoreCase);

    private bool Matches(string line) => Matches(line, _filter);

    private void OnLine(LogChannel channel, string line)
    {
        if (_paused || !Matches(line))
        {
            return;
        }

        lock (_gate)
        {
            _pending.Append(line).Append(Environment.NewLine);
        }
    }

    private void Flush()
    {
        string text;
        lock (_gate)
        {
            if (_pending.Length == 0)
            {
                return;
            }

            text = _pending.ToString();
            _pending.Clear();
        }

        var following = _text.VerticalOffset + _text.ViewportHeight >= _text.ExtentHeight - 2;
        if (_shownLength + text.Length > MaxCharacters)
        {
            var kept = _text.Text + text;
            var cut = kept.IndexOf('\n', kept.Length - MaxCharacters / 2);
            _text.Text = cut < 0 ? kept : kept[(cut + 1)..];
            _shownLength = cut < 0 ? kept.Length : kept.Length - cut - 1;
        }
        else
        {
            _text.AppendText(text);
            _shownLength += text.Length;
        }

        if (following)
        {
            _text.ScrollToEnd();
        }

        UpdateEmpty();
        UpdateJump();
    }
}
