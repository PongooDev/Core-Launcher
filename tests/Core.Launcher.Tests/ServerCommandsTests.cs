using System.IO.Pipes;
using System.Text;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher.Tests;

/// <summary>The Logs page's commands to a hosted server.</summary>
public sealed class ServerCommandsTests
{
    // No real process has these ids, so a server running on this PC is never written to.
    private static int FakeId() => -Random.Shared.Next(1, int.MaxValue);

    [Fact]
    public async Task ACommandReachesTheServersPipeAsOneMessage()
    {
        var id = FakeId();
        await using var server = new NamedPipeServerStream(ServerCommands.PipeName(id), PipeDirection.In, 1, PipeTransmissionMode.Message, PipeOptions.Asynchronous);
        var read = Task.Run(async () =>
        {
            await server.WaitForConnectionAsync(TestContext.Current.CancellationToken);
            var buffer = new byte[ServerCommands.MaxBytes];
            return Encoding.UTF8.GetString(buffer, 0, await server.ReadAsync(buffer, TestContext.Current.CancellationToken));
        }, TestContext.Current.CancellationToken);

        Assert.Null(await ServerCommands.SendAsync(id, "  giveweapon Scar /Zoë/ ", TestContext.Current.CancellationToken));
        Assert.Equal("giveweapon Scar /Zoë/", await read);
    }

    [Fact]
    public async Task AServerWithoutThePipeSaysSo() =>
        Assert.Contains("takes no commands", await ServerCommands.SendAsync(FakeId(), "players", TestContext.Current.CancellationToken));

    [Fact]
    public async Task EmptyAndTooLongCommandsAreNotSent()
    {
        Assert.NotNull(await ServerCommands.SendAsync(FakeId(), "  ", TestContext.Current.CancellationToken));
        Assert.Contains("too long", await ServerCommands.SendAsync(FakeId(), new string('a', ServerCommands.MaxBytes + 1), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void OnlyAServersTabTakesCommands()
    {
        Assert.Null(new LogTabViewModel(new("Backend")).Server);
        Assert.Equal(2, new LogTabViewModel(new("Server 2"), 2).Server);
    }
}
