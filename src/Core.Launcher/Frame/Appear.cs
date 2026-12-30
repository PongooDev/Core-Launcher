using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Core.Launcher;

/// <summary>
/// <c>local:Appear.From="0,8"</c>: the element fades in and slides the last few pixels to its place each time it is
/// shown. Nothing moves when animations are off, and nothing keeps running afterwards.
/// </summary>
public static class Appear
{
    public static readonly DependencyProperty FromProperty = DependencyProperty.RegisterAttached("From", typeof(Vector), typeof(Appear), new PropertyMetadata(default(Vector), OnFromChanged));

    /// <summary>Set by the window; without it (tests, setup) only Windows' own switch counts.</summary>
    public static Func<bool>? Allowed { get; set; }

    public static Vector GetFrom(DependencyObject element) => (Vector)element.GetValue(FromProperty);

    public static void SetFrom(DependencyObject element, Vector value) => element.SetValue(FromProperty, value);

    private static void OnFromChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is FrameworkElement element)
        {
            element.IsVisibleChanged -= OnVisibleChanged;
            element.IsVisibleChanged += OnVisibleChanged;
        }
    }

    private static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true || !(Allowed?.Invoke() ?? SystemParameters.ClientAreaAnimation))
        {
            return;
        }

        var element = (FrameworkElement)sender;
        var from = GetFrom(element);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromMilliseconds(190);
        // FillBehavior.Stop: the value goes back to the element's own, so no clock holds on to it.
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        var slide = new TranslateTransform();
        element.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from.X, 0, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from.Y, 0, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }
}
