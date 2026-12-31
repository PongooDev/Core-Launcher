using System.Windows;
using System.Windows.Controls;

namespace Core.Launcher;

/// <summary>
/// A page that is made when it is first shown, or before that by <see cref="Make"/> once the launcher has nothing else to
/// do: the window opens without waiting for pages nobody looks at yet.
/// </summary>
public sealed class LazyPage : Decorator
{
    public Type? Page { get; set; }

    public void Make()
    {
        if (Child is null && Page is not null)
        {
            Child = (UIElement)Activator.CreateInstance(Page)!;
        }
    }

    /// <summary>A collapsed element isn't measured, so this comes with the first look at it.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        Make();
        return base.MeasureOverride(constraint);
    }
}
