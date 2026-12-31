namespace Core.Launcher.Hosting.Processes;

/// <summary>What the end of the engine's log says it was, as far as there is something the player can do about it.</summary>
public enum CrashCause
{
    Unknown,
    Memory,
    VideoMemory,
    Graphics,
    Files,
}

/// <summary>A game or server that went down by itself: not closed by the player, stopped by the launcher or done with its match.</summary>
/// <param name="Hang">The engine closed it because it stood still.</param>
/// <param name="Logs">Its logs in <see cref="LauncherPaths.CoreLogs"/>, the engine's own among them.</param>
public sealed record GameCrash(DateTimeOffset At, uint Code, TimeSpan Ran, bool Hang, CrashCause Cause, IReadOnlyList<string> Logs)
{
    /// <summary>What the engine exits with after a fatal error (FPlatformMisc::RequestExit with GIsCriticalError set).</summary>
    public const uint FatalError = 3;

    private const uint ConsoleClosed = 0xC000013A;
    private const uint LoggedOff = 0xC000026B;

    /// <summary>
    /// Whether a process that ended with <paramref name="code"/> crashed: the engine's own code for a fatal error, or one of
    /// Windows' errors such as an access violation. Not 0 (closed, or its match is over), 1 (Task Manager), or a server whose
    /// console window was closed or whose user logged off.
    /// </summary>
    public static bool IsCrash(uint code) => code == FatalError || code >= 0xC0000000 && code is not (ConsoleClosed or LoggedOff);

    /// <summary>What to try, or null when the log names nothing the player can do.</summary>
    public string? Hint => Cause switch
    {
        CrashCause.Memory => "The PC ran out of memory. Close other programs or run fewer servers",
        CrashCause.VideoMemory => "The graphics card ran out of memory. Turn Fortnite's graphics down",
        CrashCause.Graphics => "The graphics card stopped answering. Update its driver, and undo any overclocking",
        CrashCause.Files => "A game file couldn't be read. Extract the build again",
        _ => null,
    };
}
