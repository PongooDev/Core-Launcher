using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// Settings, Look and sound: the ready-made themes, the player's own six colours, and the code that carries a theme to a
/// friend. The code box shows the theme in use; type or paste another one there to use that.
/// </summary>
public partial class ThemePanel : UserControl
{
    private static readonly string[] ColorNames = ["Darkest", "Dark", "Middle", "Light", "Buttons", "Marks"];

    private readonly LauncherParts _parts;
    private readonly RadioButton _own;
    private readonly Button[] _colors;
    private GradientTheme? _shown;
    private bool _showing;
    private int _picking;

    public ThemePanel(LauncherParts parts)
    {
        InitializeComponent();
        _parts = parts;
        foreach (var preset in GradientTheme.Presets)
        {
            Choices.Children.Add(Choice(preset.Name, preset, () => preset.Id));
        }

        _own = Choice("My own", GradientTheme.Of(parts.Look.Current), () => LookSettings.OwnTheme);
        Choices.Children.Add(_own);
        _colors = [.. ColorNames.Select((name, index) =>
        {
            var button = new Button { Style = (Style)Resources["ColorButton"], Content = name };
            button.Click += (_, _) => Pick(index);
            return button;
        })];
        foreach (var button in _colors)
        {
            Own.Children.Add(button);
        }

        Picker.Moving += color => _colors[_picking].Background = new SolidColorBrush(color);
        Picker.Picked += OnPicked;
        parts.Look.Changed += Show;
        Show();
    }

    private RadioButton Choice(string name, GradientTheme theme, Func<string> id)
    {
        var choice = new RadioButton { Style = (Style)Resources["ThemeButton"], Content = name, GroupName = "Theme", Background = Sky(theme), Tag = theme.Id };
        choice.Click += (_, _) => Use(id());
        return choice;
    }

    private static ImageBrush Sky(GradientTheme theme)
    {
        var sky = new ImageBrush(StormPainter.Paint(theme, 128, 72)) { Stretch = Stretch.UniformToFill };
        sky.Freeze();
        return sky;
    }

    private void Show()
    {
        var look = _parts.Look.Current;
        var theme = GradientTheme.Of(look);
        NextPicture.Visibility = look.Pictures ? Visibility.Visible : Visibility.Collapsed;
        if (theme == _shown)
        {
            return;
        }

        _shown = theme;
        _showing = true;
        var own = theme.Id == LookSettings.OwnTheme;
        foreach (RadioButton choice in Choices.Children)
        {
            choice.IsChecked = choice == _own ? own : !own && (string)choice.Tag == theme.Id;
        }

        if (look.OwnGradient is not null)
        {
            _own.Background = Sky(GradientTheme.Own(look) ?? theme);
        }

        Own.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (button, color) in _colors.Zip(theme.Colors))
        {
            button.Background = new SolidColorBrush(color);
        }

        Code.Text = ThemeCode.Write(theme);
        CodeButton.Content = "Copy code";
        _showing = false;
    }

    private void Use(string id) => _parts.Look.Change(look =>
    {
        // The first one of their own starts from what they were looking at.
        if (id == LookSettings.OwnTheme && GradientTheme.Own(look) is null)
        {
            look.OwnGradient = GradientTheme.Of(look).ToHex();
        }

        look.Theme = id;
        Say(null);
    });

    private void Pick(int index)
    {
        _picking = index;
        Picker.Show(((SolidColorBrush)_colors[index].Background).Color);
        PickerPopup.PlacementTarget = _colors[index];
        PickerPopup.IsOpen = true;
    }

    private void OnPicked(Color color) => _parts.Look.Change(look =>
    {
        var colors = GradientTheme.Of(look).ToHex();
        colors[_picking] = GradientTheme.Hex(color);
        (look.OwnGradient, look.Theme) = (colors, LookSettings.OwnTheme);
    });

    private void OnCodeChanged(object sender, TextChangedEventArgs e)
    {
        if (!_showing)
        {
            CodeButton.Content = "Use code";
            Say(null);
        }
    }

    private void OnCodeKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnCode(sender, e);
            e.Handled = true;
        }
    }

    private void OnCode(object sender, RoutedEventArgs e)
    {
        var code = ThemeCode.Write(_shown!);
        if (Code.Text == code)
        {
            try
            {
                Clipboard.SetText(code);
                Say("Copied. A friend pastes it into this box.");
            }
            catch (COMException)
            {
                // Another program holds the clipboard.
                Say("Couldn't copy it. Try again.");
            }

            return;
        }

        if (ThemeCode.Read(Code.Text) is not { } colors)
        {
            Say("That isn't a whole code. It looks like the one that was here.");
            return;
        }

        var preset = GradientTheme.Presets.FirstOrDefault(preset => preset.Colors.SequenceEqual(colors));
        // Colours of their own that no preset has would be gone: only one set is kept.
        if (preset is null && GradientTheme.Own(_parts.Look.Current) is { } own && !own.Colors.SequenceEqual(colors) &&
            !GradientTheme.Presets.Any(known => known.Colors.SequenceEqual(own.Colors)) &&
            !MessageDialog.Ask(Window.GetWindow(this), "Replace your own colours?", $"This code takes their place. To keep yours, write down their code first:\n{ThemeCode.Write(own)}", "Replace", "Keep mine"))
        {
            return;
        }

        _shown = null;
        _parts.Look.Change(look =>
        {
            if (preset is null)
            {
                look.OwnGradient = [.. colors.Select(GradientTheme.Hex)];
            }

            look.Theme = preset?.Id ?? LookSettings.OwnTheme;
        });
        // The same theme again changes nothing, and the box still holds what was typed.
        _shown = null;
        Show();
        Say("Done.");
    }

    private void OnNextPicture(object sender, RoutedEventArgs e) => _parts.Backdrop.Next();

    private void Say(string? text)
    {
        Said.Text = text;
        Said.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
