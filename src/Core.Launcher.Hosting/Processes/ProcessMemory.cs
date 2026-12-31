using System.Runtime.InteropServices;
using Core.Launcher.Hosting.Native;

namespace Core.Launcher.Hosting.Processes;

public static class ProcessMemory
{
    /// <summary>The bytes of memory the process has in use now, or null when it is gone. Asks for that process alone, unlike <see cref="System.Diagnostics.Process"/>, which lists all.</summary>
    public static long? WorkingSet(int processId)
    {
        using var process = Kernel32.OpenProcess(Kernel32.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        var counters = new Kernel32.PROCESS_MEMORY_COUNTERS { cb = (uint)Marshal.SizeOf<Kernel32.PROCESS_MEMORY_COUNTERS>() };
        return !process.IsInvalid && Kernel32.GetProcessMemoryInfo(process, ref counters, counters.cb) ? (long)counters.WorkingSetSize : null;
    }
}
