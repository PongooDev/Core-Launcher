using System.Windows.Controls;

namespace Core.Launcher;

public partial class HomePage : UserControl
{
    public HomePage()
    {
        InitializeComponent();
        // The cards take what the build's name and the running games leave, and neither depends on them.
        SizeChanged += (_, _) => Fit();
        Playing.SizeChanged += (_, _) => Fit();
        Hello.SizeChanged += (_, _) => Fit();
        DataContextChanged += (_, _) => Fit();
    }

    private void Fit()
    {
        if (DataContext is MainViewModel { Parts.Hello: { } hello } && ActualWidth > 0)
        {
            var free = ActualHeight - Bar.Height - Playing.Margin.Bottom - Playing.ActualHeight;
            hello.Room = JumpBackIn.Fit(ActualWidth - Top.Margin.Right, free);
            Ask.Width = Math.Min(564, ActualWidth - Top.Margin.Right);
            Ask.Fit(free - Hello.ActualHeight);
        }
    }
}
