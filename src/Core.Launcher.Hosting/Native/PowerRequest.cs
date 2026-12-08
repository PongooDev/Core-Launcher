using System.Runtime.InteropServices;

namespace Core.Launcher.Hosting.Native;

/// <summary>
/// Keeps the PC from sleeping on its idle timer while a game server runs, as a power request (it shows in
/// "powercfg /requests" with its reason). The display may still turn off. A request belongs to its handle, not a thread,
/// so one per server is held for as long as it runs. Null where Windows refuses it.
/// </summary>
internal sealed class PowerRequest : IDisposable
{
    private readonly SafeKernelHandle _handle;
    private int _cleared;

    private PowerRequest(SafeKernelHandle handle)
    {
        _handle = handle;
    }

    public static PowerRequest? KeepSystemAwake(string reason)
    {
        var text = Marshal.StringToHGlobalUni(reason);
        try
        {
            var context = new Kernel32.REASON_CONTEXT
            {
                Version = Kernel32.POWER_REQUEST_CONTEXT_VERSION,
                Flags = Kernel32.POWER_REQUEST_CONTEXT_SIMPLE_STRING,
                SimpleReasonString = text,
            };
            var handle = Kernel32.PowerCreateRequest(context);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }

            if (!Kernel32.PowerSetRequest(handle, Kernel32.PowerRequestSystemRequired))
            {
                handle.Dispose();
                return null;
            }

            return new PowerRequest(handle);
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(text);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _cleared, 1) == 0)
        {
            Kernel32.PowerClearRequest(_handle, Kernel32.PowerRequestSystemRequired);
            _handle.Dispose();
        }
    }
}
