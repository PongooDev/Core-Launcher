using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace Core.Launcher.Tests;

/// <summary>The outline round a control: only for a player who moves with the keyboard, never left behind by a click.</summary>
public sealed class KeyFocusTests
{
    [Fact]
    public void AClickLeavesNoOutlineAndTheKeyboardStillHasOne() => OnUi(() =>
    {
        // Registers the pack addresses a resource is loaded by; without it this only passed after another window test.
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
        var theme = new ResourceDictionary { Source = new Uri("/CoreLauncher;component/Theme.xaml", UriKind.Relative) };
        var button = new Button { Content = "Save", Style = (Style)theme[typeof(Button)] };
        var next = new Button { Content = "Next", Style = (Style)theme[typeof(Button)] };
        var root = new StackPanel { Resources = theme, Children = { button, next } };
        using var source = new HwndSource(new HwndSourceParameters("KeyFocusTests") { Width = 200, Height = 200, WindowStyle = 0 }) { RootVisual = root };
        root.UpdateLayout();
        var outline = Assert.IsType<Border>(button.Template.FindName("Focus", button));
        var second = Assert.IsType<Border>(next.Template.FindName("Focus", next));

        Click(button);
        Focus(button, null);
        Assert.Equal((false, Visibility.Collapsed), (KeyFocus.GetShown(button), outline.Visibility));

        button.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Tab) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Focus(next, button);
        Assert.Equal((true, Visibility.Visible, Visibility.Collapsed), (KeyFocus.GetShown(next), second.Visibility, outline.Visibility));

        Click(button);
        Focus(button, next);
        Assert.Equal((Visibility.Collapsed, Visibility.Collapsed), (second.Visibility, outline.Visibility));
    });

    [Theory]
    [InlineData(Key.Tab, true)]
    [InlineData(Key.Down, true)]
    [InlineData(Key.W, false)]
    [InlineData(Key.System, false)]
    [InlineData(Key.Enter, false)]
    public void OnlyTheKeysThatMoveTheFocusCount(Key key, bool moves) => Assert.Equal(moves, KeyFocus.Moves(key));

    private static void Click(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });

    private static void Focus(Control now, Control? before)
    {
        before?.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, before, now) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
        now.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, before, now) { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
    }

    private static void OnUi(Action test)
    {
        Exception? failure = null;
        var ui = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        }
    }
}
