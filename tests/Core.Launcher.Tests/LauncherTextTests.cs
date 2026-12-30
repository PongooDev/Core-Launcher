namespace Core.Launcher.Tests;

/// <summary>The "up 12m 4s" reading on a server card: short enough for the line it sits on, no unit math in the view.</summary>
public sealed class LauncherTextTests
{
    [Theory]
    [InlineData(0, 0, 0, "0s")]
    [InlineData(0, 0, 30, "30s")]
    [InlineData(0, 5, 0, "5m")]
    [InlineData(0, 5, 10, "5m 10s")]
    [InlineData(0, 59, 59, "59m 59s")]
    [InlineData(2, 0, 0, "2h")]
    [InlineData(2, 3, 0, "2h 3m")]
    [InlineData(25, 0, 0, "25h")]
    public void ElapsedReadsLikeATimeOnALabel(int hours, int minutes, int seconds, string expected)
    {
        Assert.Equal(expected, MainViewModel.Elapsed(new TimeSpan(hours, minutes, seconds)));
    }

    [Fact]
    public void PortsReadLikeARouterField()
    {
        Assert.Equal("7777, 15000", MainViewModel.PortsText([7777, 15000, 7777]));
    }

    [Fact]
    public void PortsHintAlsoNamesTheBackendsTcpPortButOnlyForYourOwn()
    {
        Assert.Equal("Playing with friends outside your network? Forward UDP 7777, 15000 and TCP 5595 (the backend) on your router.", MainViewModel.PortsHintText([7777, 15000], 5595));
        Assert.Equal("Playing with friends outside your network? Forward UDP 7777, 15000 on your router.", MainViewModel.PortsHintText([7777, 15000], null));
        Assert.Equal("", MainViewModel.PortsHintText([], 5595));
    }

    [Theory]
    [InlineData(false, 5600, 0, 5600)]
    [InlineData(false, null, 5595, 5595)]
    [InlineData(false, null, 0, null)]
    [InlineData(true, 5600, 5595, null)]
    public void TheForwardedBackendPortIsTheLiveOneThenTheConfiguredOne(bool useRemote, int? livePort, int configuredPort, int? expected)
    {
        Assert.Equal(expected, MainViewModel.BackendForwardPort(useRemote, livePort, configuredPort));
    }

    [Fact]
    public void DiagnosticsGiveOneReadingPerLine()
    {
        var report = MainViewModel.Diagnostics("v1.6.0", "Windows · .NET 10", @"C:\data", "11.20 (CL-10297577)", "build-1234", "Running · port 5595", "2 / 2 ready", @"C:\data\Logs");

        Assert.Equal(string.Join(Environment.NewLine, new[]
        {
            "Core Launcher v1.6.0",
            "OS: Windows · .NET 10",
            @"Data folder: C:\data",
            "Build: 11.20 (CL-10297577)",
            "Core: build-1234",
            "Backend: Running · port 5595",
            "Servers: 2 / 2 ready",
            @"Logs: C:\data\Logs",
        }), report);
    }
}
