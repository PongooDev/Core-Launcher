using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Core.Launcher;

/// <summary>
/// The outline round what the keyboard is on, for the styles' triggers. WPF's own IsKeyboardFocused is also true after a click,
/// so the outline stayed on what was clicked last; this one is only true once the player moved there with the keyboard. Boxes
/// to type in keep IsKeyboardFocused: there it says where the text goes.
/// </summary>
public static class KeyFocus
{
    private static readonly DependencyPropertyKey ShownKey = DependencyProperty.RegisterAttachedReadOnly("Shown", typeof(bool), typeof(KeyFocus), new PropertyMetadata(false));

    public static readonly DependencyProperty ShownProperty = ShownKey.DependencyProperty;

    // The keys that move the focus were the last thing used, not the mouse.
    [ThreadStatic]
    private static bool _moving;

    static KeyFocus()
    {
        EventManager.RegisterClassHandler(typeof(UIElement), Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, e) => _moving |= Moves(e.Key)), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(UIElement), Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => OnMouse()), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(Control), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((sender, e) =>
        {
            if (ReferenceEquals(sender, e.NewFocus))
            {
                ((Control)sender).SetValue(ShownKey, _moving);
            }
        }), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(Control), Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((sender, e) =>
        {
            if (ReferenceEquals(sender, e.OldFocus))
            {
                ((Control)sender).ClearValue(ShownKey);
            }
        }), handledEventsToo: true);
    }

    public static bool GetShown(DependencyObject element) => (bool)element.GetValue(ShownProperty);

    internal static bool Moves(Key key) => key is Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown;

    private static void OnMouse()
    {
        if (_moving)
        {
            _moving = false;
            (Keyboard.FocusedElement as Control)?.ClearValue(ShownKey);
        }
    }
}
