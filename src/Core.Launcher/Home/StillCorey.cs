using System.Windows;
using System.Windows.Controls;

namespace Core.Launcher;

/// <summary>One still picture of Corey in a look of corey.json, his feet on the lower edge. No clock, no clicks.</summary>
public sealed class StillCorey : Canvas
{
    public static readonly DependencyProperty LookProperty = DependencyProperty.Register(nameof(Look), typeof(string), typeof(StillCorey),
        new PropertyMetadata(null, (target, _) => ((StillCorey)target).Draw()));

    public StillCorey()
    {
        IsHitTestVisible = false;
        SizeChanged += (_, _) => Draw();
    }

    public string? Look
    {
        get => (string?)GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    /// <summary>His pixels to the right of his feet: some seasons have something standing there.</summary>
    private const int Beside = 25;

    /// <summary>Units for one of his pixels.</summary>
    public double Unit { get; set; } = 2;

    private void Draw()
    {
        Children.Clear();
        if (Look is null || ActualWidth <= 0 || !CoreySheet.Shared.Looks.TryGetValue(Look, out var look))
        {
            return;
        }

        var picture = new SpriteView(Unit, glow: false);
        picture.Wear(look.Pieces, 0);
        picture.Play("idle", 0);
        Children.Add(picture);
        picture.MoveTo(new Point(ActualWidth - Beside * picture.Unit, ActualHeight));
    }
}
