namespace Core.Launcher.Hosting.Native;

internal static class ConsoleControl
{
    private static readonly Lock Gate = new();

    /// <summary>
    /// Sends Ctrl+Break to a process started in its own process group with a console of its own. The launcher has no
    /// console, so it attaches to the child's for the call; a launcher that already has one (a test host) can't.
    /// </summary>
    public static bool SendCtrlBreak(int processGroupId)
    {
        lock (Gate)
        {
            if (Kernel32.GetConsoleWindow() != 0 || !Kernel32.AttachConsole((uint)processGroupId))
            {
                return false;
            }

            try
            {
                return Kernel32.GenerateConsoleCtrlEvent(Kernel32.CTRL_BREAK_EVENT, (uint)processGroupId);
            }
            finally
            {
                Kernel32.FreeConsole();
            }
        }
    }

    public enum QuickEditResult
    {
        /// <summary>The process has no console yet (or has exited); try again later.</summary>
        NoConsole,
        Disabled,
        /// <summary>The launcher has a console of its own (a test host) or the console's mode can't be read or set.</summary>
        Unavailable,
    }

    /// <summary>
    /// Turns QuickEdit off in a process's console. With it on, a click in the console starts a selection and every
    /// write to it (UE's -log console output) blocks the writing thread, the server's game thread, until the selection
    /// is cleared. The console's mode belongs to the console, so it is set from outside by attaching to it.
    /// </summary>
    public static QuickEditResult DisableQuickEdit(int processId)
    {
        lock (Gate)
        {
            if (Kernel32.GetConsoleWindow() != 0)
            {
                return QuickEditResult.Unavailable;
            }

            if (!Kernel32.AttachConsole((uint)processId))
            {
                return QuickEditResult.NoConsole;
            }

            try
            {
                using var input = Kernel32.CreateFile("CONIN$", Kernel32.GENERIC_READ | Kernel32.GENERIC_WRITE,
                    Kernel32.FILE_SHARE_READ | Kernel32.FILE_SHARE_WRITE, 0, Kernel32.OPEN_EXISTING, 0, 0);
                if (input.IsInvalid || !Kernel32.GetConsoleMode(input, out var mode))
                {
                    return QuickEditResult.Unavailable;
                }

                // ENABLE_EXTENDED_FLAGS must be set for a change to ENABLE_QUICK_EDIT_MODE to take effect.
                return Kernel32.SetConsoleMode(input, (mode & ~Kernel32.ENABLE_QUICK_EDIT_MODE) | Kernel32.ENABLE_EXTENDED_FLAGS)
                    ? QuickEditResult.Disabled
                    : QuickEditResult.Unavailable;
            }
            finally
            {
                Kernel32.FreeConsole();
            }
        }
    }
}
