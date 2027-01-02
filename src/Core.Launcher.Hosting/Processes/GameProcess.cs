using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Core.Launcher.Hosting.Native;
using Microsoft.Win32.SafeHandles;

namespace Core.Launcher.Hosting.Processes;

/// <param name="FullSpeedInBackground">
/// A game server: opts the process out of Windows' power throttling (<see cref="ProcessPower.ExemptFromPowerThrottling"/>)
/// and starts it above normal priority (<see cref="ProcessPower.RaisePriority"/>).
/// </param>
public sealed record GameLaunch(string Executable, string Arguments, IReadOnlyList<string> Dlls, bool StartMinimized, bool FullSpeedInBackground = false);

/// <summary>
/// A game process started the way Core-Docs/Tools/run_server.py does: created suspended, each DLL's LoadLibraryW queued
/// as an APC on the main thread (it runs after loader init, before the exe's CRT and WinMain), then resumed.
/// </summary>
public sealed class GameProcess : IDisposable
{
    private static readonly nint LoadLibraryW = NativeLibrary.GetExport(NativeLibrary.Load("kernel32.dll"), "LoadLibraryW");

    /// <summary>
    /// The OpenSSL 1.0.2 in the older builds crashes the first time it hashes on a CPU with SHA extensions (4.4.2 and 3.5.1:
    /// exe+0x14FA3, movaps in sha1_block_data_order_shaext). The value clears that CPU bit alone. OpenSSL reads it from the
    /// CRT's copy of the environment, made before a DLL of Core's runs, so the process has to be created with it. Builds
    /// whose OpenSSL doesn't read it (12.x) ignore it. Core sets the same for servers (CoreV2's Server/Boot.cpp).
    /// </summary>
    internal const string OpenSslVariable = "OPENSSL_ia32cap";
    internal const string OpenSslWithoutShaExtensions = ":~0x20000000";

    private readonly SafeProcessHandle _process;
    private readonly RegisteredWaitHandle _exitWait;
    private readonly ProcessExitWaitHandle _exitHandle;
    private readonly TaskCompletionSource<uint> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private GameProcess(SafeProcessHandle process, int id, bool? fullSpeed)
    {
        _process = process;
        Id = id;
        FullSpeedInBackground = fullSpeed;
        _exitHandle = new ProcessExitWaitHandle(process);
        _exitWait = ThreadPool.RegisterWaitForSingleObject(_exitHandle, (_, _) => _exited.TrySetResult(ExitCode()), null, Timeout.Infinite, true);
    }

    public int Id { get; }

    /// <summary>Null when the launch didn't ask for it; otherwise whether Windows accepted the power throttling opt-out.</summary>
    public bool? FullSpeedInBackground { get; }

    public Task<uint> Exited => _exited.Task;

    /// <summary>The launcher's environment as CreateProcessW takes it, with <see cref="OpenSslVariable"/> unless the user set it.</summary>
    internal static string EnvironmentBlock(IDictionary environment)
    {
        var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [OpenSslVariable] = OpenSslWithoutShaExtensions };
        foreach (DictionaryEntry variable in environment)
        {
            variables[(string)variable.Key] = (string?)variable.Value ?? "";
        }

        return string.Concat(variables.Select(variable => $"{variable.Key}={variable.Value}\0")) + '\0';
    }

    public static unsafe GameProcess Start(GameLaunch launch, JobObject job)
    {
        var commandLine = CommandLine.Quote(launch.Executable) + (launch.Arguments.Length > 0 ? " " + launch.Arguments : "");
        var startup = new Kernel32.STARTUPINFOW { cb = Marshal.SizeOf<Kernel32.STARTUPINFOW>() };
        if (launch.StartMinimized)
        {
            startup.dwFlags = Kernel32.STARTF_USESHOWWINDOW;
            startup.wShowWindow = Kernel32.SW_SHOWMINNOACTIVE;
        }

        // CreateProcessW may write to the command line buffer, so it gets its own copy.
        var buffer = (commandLine + '\0').ToCharArray();
        Kernel32.PROCESS_INFORMATION information;
        fixed (char* line = buffer)
        fixed (char* environment = EnvironmentBlock(Environment.GetEnvironmentVariables()))
        {
            var flags = Kernel32.CREATE_SUSPENDED | Kernel32.CREATE_UNICODE_ENVIRONMENT | (launch.FullSpeedInBackground ? Kernel32.ABOVE_NORMAL_PRIORITY_CLASS : 0);
            if (!Kernel32.CreateProcess(launch.Executable, line, 0, 0, false, flags, (nint)environment,
                    Path.GetDirectoryName(launch.Executable)!, startup, out information))
            {
                var error = Marshal.GetLastPInvokeError();
                throw new Win32Exception(error, Explain.StartFailure(error, launch.Executable));
            }
        }

        var process = new SafeProcessHandle(information.hProcess, true);
        using var thread = new SafeKernelHandle(information.hThread);
        bool? fullSpeed = null;
        try
        {
            job.Assign(process);
            if (launch.FullSpeedInBackground)
            {
                fullSpeed = ProcessPower.ExemptFromPowerThrottling(process);
            }

            foreach (var dll in launch.Dlls)
            {
                QueueLoadLibrary(process, thread, dll);
            }

            if (Kernel32.ResumeThread(thread) == uint.MaxValue)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "ResumeThread failed");
            }
        }
        catch
        {
            Kernel32.TerminateProcess(process, 1);
            process.Dispose();
            throw;
        }

        return new GameProcess(process, (int)information.dwProcessId, fullSpeed);
    }

    /// <summary>
    /// Turns QuickEdit off in the process's console once it has one (UE opens its -log console during PreInit, after
    /// a packed exe's stub has run, so its time varies by build). Gives up at the timeout or when the process exits.
    /// </summary>
    internal async Task<ConsoleControl.QuickEditResult> DisableQuickEditAsync(TimeSpan timeout, CancellationToken cancellation = default)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var result = ConsoleControl.DisableQuickEdit(Id);
            if (result != ConsoleControl.QuickEditResult.NoConsole || Exited.IsCompleted || DateTime.UtcNow >= deadline)
            {
                return result;
            }

            await Task.Delay(250, cancellation);
        }
    }

    /// <summary>
    /// Gives the console host of the process's -log console the server's treatment (<see cref="ProcessPower.ConsoleHostsOf"/>)
    /// once it exists. Returns how many hosts were changed; 0 at the timeout, when the process exits, or when Windows
    /// Terminal hosts the console.
    /// </summary>
    internal async Task<int> TuneConsoleHostAsync(TimeSpan timeout, CancellationToken cancellation = default)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var hosts = ProcessPower.ConsoleHostsOf(Id);
            if (hosts.Count > 0)
            {
                return hosts.Count(ProcessPower.TuneLikeServer);
            }

            if (Exited.IsCompleted || DateTime.UtcNow >= deadline)
            {
                return 0;
            }

            await Task.Delay(250, cancellation);
        }
    }

    private static unsafe void QueueLoadLibrary(SafeProcessHandle process, SafeKernelHandle thread, string dll)
    {
        var path = (dll + '\0').ToCharArray();
        var size = (nuint)(path.Length * sizeof(char));
        var remote = Kernel32.VirtualAllocEx(process, 0, size, Kernel32.MEM_COMMIT | Kernel32.MEM_RESERVE, Kernel32.PAGE_READWRITE);
        if (remote == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "VirtualAllocEx failed");
        }

        fixed (char* local = path)
        {
            if (!Kernel32.WriteProcessMemory(process, remote, local, size, out _))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "WriteProcessMemory failed");
            }
        }

        if (Kernel32.QueueUserAPC(LoadLibraryW, thread, remote) == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"QueueUserAPC failed for {dll}");
        }
    }

    /// <summary>
    /// Waits until every DLL shows up in the process's module list, the process exits or the timeout; returns the ones
    /// that didn't. <paramref name="seen"/> is called for each as it shows up.
    /// </summary>
    public Task<IReadOnlyList<string>> WaitForModulesAsync(IReadOnlyList<string> dlls, TimeSpan timeout, CancellationToken cancellation = default, Action<string>? seen = null) =>
        WaitForModulesAsync(LoadedModules, dlls, Exited, timeout, ModulePollInterval, seen, cancellation);

    private static readonly TimeSpan ModulePollInterval = TimeSpan.FromMilliseconds(500);

    internal static async Task<IReadOnlyList<string>> WaitForModulesAsync(Func<IReadOnlySet<string>> modules, IReadOnlyList<string> dlls, Task exited,
        TimeSpan timeout, TimeSpan interval, Action<string>? seen, CancellationToken cancellation = default)
    {
        var missing = dlls.ToList();
        var deadline = DateTime.UtcNow + timeout;
        while (missing.Count > 0 && DateTime.UtcNow < deadline && !exited.IsCompleted)
        {
            var loaded = modules();
            foreach (var dll in missing.Where(dll => loaded.Contains(Path.GetFullPath(dll))).ToList())
            {
                missing.Remove(dll);
                seen?.Invoke(dll);
            }

            if (missing.Count > 0)
            {
                await Task.WhenAny(exited, Task.Delay(interval, cancellation));
                cancellation.ThrowIfCancellationRequested();
            }
        }

        return missing;
    }

    private HashSet<string> LoadedModules()
    {
        var modules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var process = Process.GetProcessById(Id);
            foreach (ProcessModule module in process.Modules)
            {
                modules.Add(module.FileName);
            }
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or ArgumentException)
        {
            // The module list can't be read while the loader is still mapping the image; the caller retries.
        }

        return modules;
    }

    public IReadOnlyList<int> UdpPorts() => UdpTable.PortsOwnedBy(Id);

    /// <summary>The processor time it has used so far; zero when Windows doesn't say.</summary>
    public TimeSpan ProcessorTime =>
        Kernel32.GetProcessTimes(_process, out _, out _, out var kernel, out var user) ? TimeSpan.FromTicks(kernel + user) : TimeSpan.Zero;

    public void Terminate()
    {
        if (!Exited.IsCompleted)
        {
            Kernel32.TerminateProcess(_process, 1);
        }
    }

    private uint ExitCode() => Kernel32.GetExitCodeProcess(_process, out var code) ? code : uint.MaxValue;

    public void Dispose()
    {
        // The exit callback reads the exit code through _process on a pool thread. Unregister(null) doesn't wait for a
        // callback that has already started, so a process that exits as it is disposed (Terminate, then Dispose) had the
        // callback read a closed handle: an unhandled ObjectDisposedException that ends the launcher.
        using (var unregistered = new ManualResetEvent(false))
        {
            if (_exitWait.Unregister(unregistered))
            {
                unregistered.WaitOne();
            }
        }

        _exitHandle.Dispose();
        _process.Dispose();
    }

    private sealed class ProcessExitWaitHandle : WaitHandle
    {
        public ProcessExitWaitHandle(SafeProcessHandle process)
        {
            SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), false);
        }
    }
}
