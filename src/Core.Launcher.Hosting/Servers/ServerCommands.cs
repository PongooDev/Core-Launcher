using System.IO;
using System.IO.Pipes;
using System.Text;

namespace Core.Launcher.Hosting.Servers;

/// <summary>
/// Sends the host's own commands to a server this launcher runs, over the pipe its Core.dll opens (CoreV2
/// FortHostCommands). The pipe takes nothing from other PCs, and neither the backend nor its remote admin panel uses it.
/// The answer shows up in the server's log.
/// </summary>
public static class ServerCommands
{
    /// <summary>What the server reads at once.</summary>
    public const int MaxBytes = 1024;

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);

    internal static string PipeName(int processId) => $"CoreV2.Server.{processId}";

    /// <summary>Null when the server took the command, otherwise why not.</summary>
    public static async Task<string?> SendAsync(int processId, string command, CancellationToken cancellation = default)
    {
        var bytes = Encoding.UTF8.GetBytes(command.Trim());
        if (bytes.Length == 0)
        {
            return "Type a command first";
        }

        if (bytes.Length > MaxBytes)
        {
            return "That command is too long";
        }

        try
        {
            await using var pipe = new NamedPipeClientStream(".", PipeName(processId), PipeDirection.Out, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(ConnectTimeout, cancellation);
            await pipe.WriteAsync(bytes, cancellation);
            return null;
        }
        catch (TimeoutException)
        {
            return "This server takes no commands: it is still starting, or its Core DLL is older than this launcher's";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"The server didn't take the command: {exception.Message}";
        }
    }
}
