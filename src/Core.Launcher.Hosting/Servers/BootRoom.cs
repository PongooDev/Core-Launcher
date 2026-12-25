using System.Runtime.CompilerServices;
using Core.Launcher.Hosting.Native;

namespace Core.Launcher.Hosting.Servers;

/// <summary>What <see cref="BootRoom"/> decides from: this PC's free memory (null when Windows doesn't say) and processors, and the game clients running on it.</summary>
public sealed record PcResources(long? FreeMemory, int Processors, int Games)
{
    public static PcResources Read(int games)
    {
        var memory = new Kernel32.MEMORYSTATUSEX { dwLength = (uint)Unsafe.SizeOf<Kernel32.MEMORYSTATUSEX>() };
        // What can still be committed counts too: with the page file full, an allocation fails although memory is free.
        long? free = Kernel32.GlobalMemoryStatusEx(ref memory) ? (long)Math.Min(memory.ullAvailPhys, memory.ullAvailPageFile) : null;
        return new PcResources(free, Environment.ProcessorCount, games);
    }
}

/// <summary>
/// Whether this PC has room to start another server while others are still booting (Core-Launcher #33). Without room the
/// servers start one after the other, as they always did.
/// </summary>
public static class BootRoom
{
    private const long GB = 1L << 30;

    /// <summary>What a booting server takes: 13.00 and 13.20 Battle Royale servers had 1.4 to 1.5 GB by "Server ready".</summary>
    public const long ServerMemory = 2 * GB;

    /// <summary>Left for everything else on the PC, the player's game first.</summary>
    public const long KeptFree = 2 * GB;

    /// <summary>
    /// The same servers used one processor for most of the boot and 1.6 at the most, above normal priority. The rest is
    /// for the backend, the servers already hosting matches and the game, whose own processors are counted by <see cref="PcResources.Games"/>.
    /// </summary>
    public const int ProcessorsPerServer = 4;

    /// <summary>What to say about a server that stopped while booting on a PC without the memory for one; null when it has it.</summary>
    public static string? LowMemory(PcResources pc) => pc.FreeMemory is { } free && free < ServerMemory
        ? FormattableString.Invariant($"Only {(double)free / GB:0.0} GB of memory is free and a server needs about {ServerMemory / GB} GB: close other programs, or host fewer servers")
        : null;

    /// <summary>
    /// Null when another server may start beside the <paramref name="booting"/> ones, otherwise why not. The memory the
    /// booting ones already took is asked for again, on the safe side.
    /// </summary>
    public static string? Refusal(PcResources pc, int booting)
    {
        var together = Math.Max(1, pc.Processors / ProcessorsPerServer - pc.Games);
        if (booting >= together)
        {
            return $"with {pc.Processors} processors{(pc.Games > 0 ? " and a game running" : "")}, this PC starts {(together == 1 ? "one server" : $"{together} servers")} at a time";
        }

        var needed = (booting + 1) * ServerMemory + KeptFree;
        return pc.FreeMemory is not { } free ? "Windows doesn't say how much memory is free"
            : free < needed ? FormattableString.Invariant($"{(double)free / GB:0.0} GB of memory is free, starting together needs {needed / GB} GB")
            : null;
    }
}
