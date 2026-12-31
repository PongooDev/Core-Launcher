using System.Runtime.InteropServices;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Logging;

/// <summary>"Send logs": the launcher's newest logs, cleaned, as a zip in the player's Downloads folder.</summary>
public static partial class SupportLogs
{
    public static LogBundleResult Write(LauncherPaths paths, LauncherSettings settings, IEnumerable<string> logins, string about, string? folder = null, CancellationToken cancellation = default, ReportAbout first = ReportAbout.Launcher, IReadOnlyList<string>? crash = null)
    {
        var builds = settings.Builds.Select(build => Path.GetDirectoryName(build.ExecutablePath)).OfType<string>().Where(directory => directory.Length > 0);
        return LogBundle.Write(LogBundle.Pick(paths.Logs, paths.CoreLogs, builds, first, crash), Redactor(settings, logins), about, folder ?? Downloads(), DateTime.Now, cancellation);
    }

    /// <summary>A redactor that knows what the launcher knows: this PC, the player, their password and their friends' backends.</summary>
    public static LogRedactor Redactor(LauncherSettings settings, IEnumerable<string> logins)
    {
        var profile = Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\', '/'));
        var friends = settings.Backend.SavedRemotes.Append(settings.Backend.Remote).ToList();
        var names = new List<(string, string)>
        {
            (Environment.UserName, "[user]"), (profile, "[user]"), (Environment.MachineName, "[pc]"), (settings.Servers.RemoteName, "[pc]"),
            (settings.PlayerName, "[player]"),
        };
        names.AddRange(logins.Select(login => (login, "[player]")));
        names.AddRange(friends.Select(friend => (friend.Name, "[friend]")));

        // The password every account without one has is no secret, and is the word "Core".
        var secrets = settings.Password.Trim().Equals(LaunchArguments.Password, StringComparison.OrdinalIgnoreCase) ? new List<string>() : [settings.Password];
        foreach (var friend in friends)
        {
            secrets.Add(friend.Address);
            if (BackendEndpoint.TryParse(friend.Address, out var endpoint, out _))
            {
                secrets.Add(endpoint.Host);
            }
        }

        return new LogRedactor(names, secrets);
    }

    /// <summary>The player's Downloads folder, wherever they moved it.</summary>
    public static string Downloads()
    {
        if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var path) == 0)
        {
            try
            {
                if (Marshal.PtrToStringUni(path) is { Length: > 0 } folder)
                {
                    return folder;
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(path);
            }
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);
}
