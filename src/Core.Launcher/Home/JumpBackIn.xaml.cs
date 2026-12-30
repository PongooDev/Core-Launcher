using System.Windows.Controls;

namespace Core.Launcher;

/// <summary>Home's greeting and the cards under it, drawn from <see cref="HomeHello"/>.</summary>
public partial class JumpBackIn : UserControl
{
    public const double CardWidth = 180;

    private const double Gap = 12;

    /// <summary>The greeting, the heading, the cards, and air under them.</summary>
    private const double Whole = 62 + 46 + 128 + 24;

    public JumpBackIn() => InitializeComponent();

    /// <summary>How many whole cards fit; none before they would touch what is below.</summary>
    public static int Fit(double width, double height) => height < Whole ? 0 : Math.Clamp((int)((width + Gap) / (CardWidth + Gap)), 0, HomeHello.Most);
}
