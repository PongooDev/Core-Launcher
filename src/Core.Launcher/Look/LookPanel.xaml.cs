using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Core.Launcher;

/// <summary>
/// Settings' Look and sound: the switches. The theme picker and the wardrobe put their own controls into
/// <c>ThemePlace</c> and <c>WardrobePlace</c>.
/// </summary>
public partial class LookPanel : UserControl
{
    private LauncherParts? _parts;
    private bool _showing;

    public LookPanel()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach();
    }

    private void Attach()
    {
        if (_parts is null && Window.GetWindow(this) is MainWindow window)
        {
            _parts = window.Parts;
            _parts.Look.Changed += Show;
            _parts.Music.Changed += Show;
        }

        Show();
    }

    private void Show()
    {
        if (_parts is null)
        {
            return;
        }

        _showing = true;
        var look = _parts.Look.Current;
        (Pictures.IsChecked, Corey.IsChecked, Animations.IsChecked, Music.IsChecked) = (look.Pictures, look.Corey, look.Animations, _parts.Music.On);
        Volume.Value = _parts.Music.Volume;
        _showing = false;
    }

    private void OnSwitch(object sender, RoutedEventArgs e)
    {
        if (_parts is null)
        {
            return;
        }

        var on = ((CheckBox)sender).IsChecked == true;
        if (sender == Music)
        {
            _parts.Music.On = on;
            return;
        }

        _parts.Look.Change(look =>
        {
            if (sender == Pictures)
            {
                look.Pictures = on;
            }
            else if (sender == Corey)
            {
                look.Corey = on;
            }
            else
            {
                look.Animations = on;
            }
        });
    }

    private void OnVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_showing && _parts is not null)
        {
            _parts.Music.Volume = e.NewValue;
        }
    }

    private void OnVolumeSet(object sender, RoutedEventArgs e) => _parts?.Music.SaveVolume();
}
