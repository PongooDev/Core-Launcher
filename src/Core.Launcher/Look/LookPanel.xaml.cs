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

    public static readonly DependencyProperty PartsProperty = DependencyProperty.Register(nameof(Parts), typeof(LauncherParts), typeof(LookPanel),
        new PropertyMetadata(null, (target, e) => ((LookPanel)target).Attach((LauncherParts?)e.NewValue)));

    public LookPanel() => InitializeComponent();

    /// <summary>Set once, from the window's model.</summary>
    public LauncherParts? Parts
    {
        get => (LauncherParts?)GetValue(PartsProperty);
        set => SetValue(PartsProperty, value);
    }

    private void Attach(LauncherParts? parts)
    {
        if (_parts is null && parts is not null)
        {
            _parts = parts;
            ThemePlace.Content = new ThemePanel(parts);
            WardrobePlace.Content = new WardrobePanel(parts);
            parts.Look.Changed += Show;
            parts.Music.Changed += Show;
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
        (Pictures.IsChecked, Corey.IsChecked, Animations.IsChecked, Music.IsChecked, OwnMusic.IsChecked) = (look.Pictures, look.Corey, look.Animations, _parts.Music.On, look.OwnMusic);
        CoreyOnBuilds.IsChecked = look.CoreyOnBuilds;
        WardrobePlace.Visibility = look.Corey ? Visibility.Visible : Visibility.Collapsed;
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
            else if (sender == OwnMusic)
            {
                look.OwnMusic = on;
            }
            else if (sender == Corey)
            {
                look.Corey = on;
            }
            else if (sender == CoreyOnBuilds)
            {
                look.CoreyOnBuilds = on;
            }
            else
            {
                look.Animations = on;
            }
        });
    }

    private void OnMusicFolder(object sender, RoutedEventArgs e)
    {
        if (_parts is null)
        {
            return;
        }

        try
        {
            System.IO.Directory.CreateDirectory(_parts.MusicFolder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_parts.MusicFolder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(Window.GetWindow(this)!, $"Couldn't open {_parts.MusicFolder}: {exception.Message}", "Core Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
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
