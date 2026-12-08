using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Core.Launcher.Hosting.Native;

/// <summary>How Windows schedules the processes the launcher starts for players: game servers, their consoles, the backend.</summary>
internal static class ProcessPower
{
    /// <summary>
    /// Windows 11 runs a process whose windows are all minimized or occluded (a server started minimized, its -log
    /// console behind the client) or that has no window at all (the backend's node) at EcoQoS, and stops honouring its
    /// timeBeginPeriod(1), so UE's tick-rate sleeps round up to the 15.6 ms default tick: the server's frame rate and
    /// game clock drop until one of its windows is shown. Opting out of both keeps it at full speed.
    /// IGNORE_TIMER_RESOLUTION is Windows 11 only; older systems reject the unknown bit, so they get the execution speed
    /// opt-out alone. Windows 8.1 and older have no ProcessPowerThrottling class and refuse both: nothing to opt out of.
    /// </summary>
    public static bool ExemptFromPowerThrottling(SafeProcessHandle process)
    {
        var size = (uint)Marshal.SizeOf<Kernel32.PROCESS_POWER_THROTTLING_STATE>();
        var state = new Kernel32.PROCESS_POWER_THROTTLING_STATE
        {
            Version = Kernel32.PROCESS_POWER_THROTTLING_CURRENT_VERSION,
            ControlMask = Kernel32.PROCESS_POWER_THROTTLING_EXECUTION_SPEED | Kernel32.PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION,
            StateMask = 0,
        };
        if (Kernel32.SetProcessInformation(process, Kernel32.ProcessPowerThrottling, state, size))
        {
            return true;
        }

        state.ControlMask = Kernel32.PROCESS_POWER_THROTTLING_EXECUTION_SPEED;
        return Kernel32.SetProcessInformation(process, Kernel32.ProcessPowerThrottling, state, size);
    }

    /// <summary>
    /// Above normal, not High or Realtime: the server's game thread wins against the player's own client and the
    /// desktop's normal-priority work on a busy PC, without starving them (the owner plays on the PC that hosts).
    /// </summary>
    public static bool RaisePriority(SafeProcessHandle process) => Kernel32.SetPriorityClass(process, Kernel32.ABOVE_NORMAL_PRIORITY_CLASS);

    /// <summary>
    /// The console host (conhost.exe, or OpenConsole.exe) Windows started for a process's console. Each line UE's -log
    /// writes to its console waits for the host to take it, so a throttled host slows the server's game thread. The host
    /// is a child of the process that opened the console. Empty when there is none (no console yet, or Windows Terminal
    /// took the console over, whose host lives under the terminal and is left alone).
    /// </summary>
    public static unsafe IReadOnlyList<int> ConsoleHostsOf(int processId)
    {
        var hosts = new List<int>();
        using var snapshot = Kernel32.CreateToolhelp32Snapshot(Kernel32.TH32CS_SNAPPROCESS, 0);
        if (snapshot.IsInvalid)
        {
            return hosts;
        }

        var entry = new Kernel32.PROCESSENTRY32W { dwSize = (uint)sizeof(Kernel32.PROCESSENTRY32W) };
        for (var more = Kernel32.Process32FirstW(snapshot, ref entry); more; more = Kernel32.Process32NextW(snapshot, ref entry))
        {
            if (entry.th32ParentProcessID != (uint)processId)
            {
                continue;
            }

            var name = new string(entry.szExeFile);
            if (name.Equals("conhost.exe", StringComparison.OrdinalIgnoreCase) || name.Equals("OpenConsole.exe", StringComparison.OrdinalIgnoreCase))
            {
                hosts.Add((int)entry.th32ProcessID);
            }
        }

        return hosts;
    }

    /// <summary>Gives a process (a server's console host) the server's treatment; false when it can't be opened or changed.</summary>
    public static bool TuneLikeServer(int processId)
    {
        using var process = Kernel32.OpenProcess(Kernel32.PROCESS_SET_INFORMATION | Kernel32.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        if (process.IsInvalid)
        {
            return false;
        }

        var exempt = ExemptFromPowerThrottling(process);
        return RaisePriority(process) && exempt;
    }
}
