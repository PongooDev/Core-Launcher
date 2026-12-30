using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// Settings, Look and sound: the ready-made themes, the player's own ones of six colours, and the code that carries a theme to a
/// friend. The code box shows the theme in use; type or paste another one there to use that.
/// </summary>
public partial class ThemePanel : UserControl
{
    private static readonly string[] ColorNames = ["Darkest", "Dark", "Middle", "Light", "Buttons", "Marks"];

    private readonly LauncherParts _parts;
    private readonly RadioButton[] _own;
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

        _own = [.. LookSettings.OwnThemes.Select(id => Choice(GradientTheme.OwnName(id), GradientTheme.Of(parts.Look.Current) with { Id = id }, () => id))];
        foreach (var own in _own)
        {
            Choices.Children.Add(own);
        }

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
        foreach (RadioButton choice in Choices.Children)
        {
            choice.IsChecked = (string)choice.Tag == theme.Id;
        }

        // An empty one shows what it would start from: the theme in use.
        foreach (var own in _own)
        {
            own.Background = Sky(GradientTheme.Own(look, (string)own.Tag) ?? theme);
        }

        Own.Visibility = LookSettings.OwnThemes.Contains(theme.Id) ? Visibility.Visible : Visibility.Collapsed;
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
        // An empty one of their own starts from what they were looking at.
        if (LookSettings.OwnThemes.Contains(id) && GradientTheme.Own(look, id) is null)
        {
            look.SetOwnColors(id, GradientTheme.Of(look).ToHex());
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
        var theme = GradientTheme.Of(look);
        var colors = theme.ToHex();
        colors[_picking] = GradientTheme.Hex(color);
        look.SetOwnColors(theme.Id, colors);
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

        var look = _parts.Look.Current;
        var known = GradientTheme.Presets.Concat(LookSettings.OwnThemes.Select(id => GradientTheme.Own(look, id)).OfType<GradientTheme>())
            .FirstOrDefault(theme => theme.Colors.SequenceEqual(colors));
        var place = GradientTheme.OwnFor(look, out var free);
        // Colours of their own would be gone: every place for them is taken.
        if (known is null && !free && GradientTheme.Own(look, place) is { } own &&
            !MessageDialog.Ask(Window.GetWindow(this), $"Replace \u201C{own.Name}\u201D?", $"All your own themes are in use, so this code takes its place. To keep it, write down its code first:\n{ThemeCode.Write(own)}", "Replace", "Keep mine"))
        {
            return;
        }

        _shown = null;
        _parts.Look.Change(look =>
        {
            if (known is null)
            {
                look.SetOwnColors(place, [.. colors.Select(GradientTheme.Hex)]);
            }

            look.Theme = known?.Id ?? place;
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
