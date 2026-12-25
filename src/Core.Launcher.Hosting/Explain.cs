using System.ComponentModel;
using System.Net;

namespace Core.Launcher.Hosting;

/// <summary>Why something failed, in words that say what to do about it, for the failures an odd PC or connection brings.</summary>
public static class Explain
{
    // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL as HRESULTs.
    private const int DiskFull = unchecked((int)0x80070070);
    private const int HandleDiskFull = unchecked((int)0x80070027);

    private const int AccessDenied = 5;
    private const int NotEnoughMemory = 8;
    private const int VirusInfected = 225;
    private const int VirusDeleted = 226;
    private const int ElevationRequired = 740;
    private const int CommitmentLimit = 1455;

    public static bool IsDiskFull(Exception exception) => exception is IOException && exception.HResult is DiskFull or HandleDiskFull;

    /// <summary>The end of a sentence ("Core-Backend isn't installed: ..."), without a full stop.</summary>
    public static string Why(Exception exception)
    {
        var message = exception.Message.Trim().TrimEnd('.');
        return exception switch
        {
            HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests } =>
                $"GitHub refused to answer ({message}). It allows 60 questions an hour from one internet connection: try again in an hour",
            HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError } =>
                $"no connection ({message}). Check this PC's internet, and that no firewall blocks the launcher",
            HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } =>
                $"no secure connection ({message}). Check this PC's date and time, and whether an antivirus scans web traffic",
            _ when IsDiskFull(exception) => $"the drive is full ({message}). Free some space on it, then try again",
            UnauthorizedAccessException => $"Windows didn't allow it ({message}). An antivirus or Controlled folder access may be blocking the launcher",
            Win32Exception { NativeErrorCode: VirusInfected or VirusDeleted } => $"an antivirus blocked it ({message}). Allow it there, then try again",
            _ => message,
        };
    }

    /// <summary>Why CreateProcess refused to start <paramref name="executable"/> (<paramref name="error"/> is Windows' code).</summary>
    public static string StartFailure(int error, string executable)
    {
        var name = Path.GetFileName(executable);
        return error switch
        {
            VirusInfected or VirusDeleted => $"An antivirus blocked {name}. Allow {Path.GetDirectoryName(executable)} there, then try again",
            ElevationRequired => $"{name} is set to run as administrator, and the launcher can't start it that way. Right-click it in {Path.GetDirectoryName(executable)}, choose Properties, Compatibility, and turn Run this program as an administrator off",
            NotEnoughMemory or CommitmentLimit => $"There isn't enough memory to start {name}. Close other programs, then try again",
            AccessDenied => $"Windows didn't allow the launcher to start {name} (access denied). An antivirus may be blocking it: allow {Path.GetDirectoryName(executable)} there, then try again",
            _ => $"Windows couldn't start {executable}: {new Win32Exception(error).Message.TrimEnd('.')} (error {error})",
        };
    }
}
