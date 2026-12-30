using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Core.Launcher;

/// <summary>The note in the top bar: a click turns the music off or on, a right click shows the volume.</summary>
public partial class MusicButton : UserControl
{
    private IMusic? _music;
    private bool _showing;

    public MusicButton()
    {
        InitializeComponent();
        Volume.Closed += (_, _) => _music?.SaveVolume();
    }

    public void Attach(IMusic music)
    {
        _music = music;
        music.Changed += Show;
        Show();
    }

    private void Show()
    {
        _showing = true;
        Note.Kind = _music!.On ? "Music" : "MusicOff";
        Toggle.ToolTip = _music.On ? "Music is on. Click to turn it off, right-click for the volume." : "Music is off. Click to turn it on.";
        System.Windows.Automation.AutomationProperties.SetName(Toggle, _music.On ? "Turn music off" : "Turn music on");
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

    private void OnVolume(object sender, MouseButtonEventArgs e) => Volume.IsOpen = true;

    private void OnLevel(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_showing && _music is not null)
        {
            _music.Volume = e.NewValue;
        }
    }
}
