namespace Core.Launcher.Tests;

/// <summary>The "up 12m 4s" reading on a server card: short enough for the line it sits on, no unit math in the view.</summary>
public sealed class LauncherTextTests
{
    [Theory]
    [InlineData(0, 0, 0, "0s")]
    [InlineData(0, 0, 30, "30s")]
    [InlineData(0, 5, 10, "5m 10s")]
    [InlineData(0, 59, 59, "59m 59s")]
    [InlineData(2, 3, 0, "2h 3m")]
    [InlineData(25, 0, 0, "25h 0m")]
    public void ElapsedReadsLikeATimeOnALabel(int hours, int minutes, int seconds, string expected)
    {
        Assert.Equal(expected, MainViewModel.Elapsed(new TimeSpan(hours, minutes, seconds)));
    }
}
