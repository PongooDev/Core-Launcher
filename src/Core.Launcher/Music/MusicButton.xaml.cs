using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Core.Launcher;

/// <summary>
/// The note in the top bar. A click turns the music off or on; resting on it, a right click, or the down key shows the
/// volume.
/// </summary>
public partial class MusicButton : UserControl
{
    private static readonly TimeSpan OpenAfter = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan CloseAfter = TimeSpan.FromMilliseconds(450);

    private readonly DispatcherTimer _hover = new();
    private IMusic? _music;
    private bool _showing;

    public MusicButton()
    {
        InitializeComponent();
        _hover.Tick += OnHover;
        IsVisibleChanged += (_, _) => Close();
        Loaded += (_, _) =>
        {
            if (Window.GetWindow(this) is { } window)
            {
                // A popup lies over every program's windows; it goes when the launcher isn't the one in front.
                window.Deactivated += (_, _) => Close();
                window.LocationChanged += (_, _) => Close();
            }
        };
    }

    public void Attach(IMusic music)
    {
        _music = music;
        music.Changed += Show;
        Show();
    }

    private bool Over => Toggle.IsMouseOver || Volume.Child.IsMouseOver;

    private void Show()
    {
        _showing = true;
        Note.Kind = _music!.On ? "Music" : "MusicOff";
        Note.Opacity = _music.On ? 1 : 0.6;
        Toggle.ToolTip = _music.On ? "Turn music off" : "Turn music on";
        AutomationProperties.SetName(Toggle, _music.On ? "Turn music off" : "Turn music on");
        Level.Value = _music.Volume;
        _showing = false;
    }

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        if (_music is not null)
        {
            _music.On = !_music.On;
        }
    }

    private void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        _hover.Stop();
        Volume.IsOpen = true;
        e.Handled = true;
    }

    private void OnEnter(object sender, MouseEventArgs e) => Wait(Volume.IsOpen ? null : OpenAfter);

    private void OnLeave(object sender, MouseEventArgs e) => Wait(Volume.IsOpen ? CloseAfter : null);

    private void Wait(TimeSpan? time)
    {
        _hover.Stop();
        if (time is { } wait)
        {
            _hover.Interval = wait;
            _hover.Start();
        }
    }

    private void OnHover(object? sender, EventArgs e)
    {
        _hover.Stop();
        if (!Volume.IsOpen)
        {
            Volume.IsOpen = Toggle.IsMouseOver && _music is { On: true };
        }
        else if (Level.IsMouseCaptureWithin)
        {
            // Still dragging, outside of it.
            Wait(CloseAfter);
        }
        else if (!Over)
        {
            Close();
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Down or Key.Apps && !Volume.IsOpen)
        {
            Volume.IsOpen = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Level.Focus());
            e.Handled = true;
        }
        else if (e.Key is Key.Escape or Key.Tab && Volume.IsOpen)
        {
            Close();
            Toggle.Focus();
            e.Handled = e.Key == Key.Escape;
        }
    }

    private void Close()
    {
        _hover.Stop();
        Volume.IsOpen = false;
    }

    private void OnClosed(object? sender, EventArgs e) => _music?.SaveVolume();

    private void OnLevel(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_showing && _music is not null)
        {
            _music.Volume = e.NewValue;
        }
    }
}
