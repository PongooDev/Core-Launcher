using System.Windows;

namespace Core.Launcher;

/// <summary>
/// What is behind everything: the theme's storm or a picture with the theme's tint, and the overlay. It fills the window,
/// takes no clicks, and follows <see cref="Hosting.Settings.LookSettings"/> by itself.
/// </summary>
public interface IBackdrop
{
    FrameworkElement View { get; }

    /// <summary>Fades to another picture now; never the one shown.</summary>
    void Next();
}
