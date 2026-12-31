using System.Globalization;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher;

/// <summary>What a row of the Servers page says of its server.</summary>
internal static class ServerTexts
{
    /// <summary>A server that crashes again within this long of the last message about it isn't told again; its row counts them.</summary>
    public static readonly TimeSpan CrashQuiet = TimeSpan.FromMinutes(15);

    public static string State(ServerSlotView slot, int players, bool hosting) => slot.State switch
    {
        ServerState.Ready => players > 0 ? "In a match" : "Ready",
        ServerState.Stopping when !hosting => "Stopping",
        _ when slot.Recovering => "Crashed, restarting",
        ServerState.Registering => "Almost ready",
        ServerState.Stopping => "Restarting",
        ServerState.Starting => slot.Restarts > 0 && !slot.Failed ? "Restarting" : "Starting",
        _ when slot.Held => "Stopped",
        _ when slot.Failed => "Didn't start",
        _ => slot.Restarts > 0 ? "Restarting" : "Waiting",
    };

    /// <summary>What <see cref="State"/> leaves open: what it waits for, or why it failed. Blank when the row says it all.</summary>
    /// <param name="next">The other build it will host after its next start: a running server keeps its own until then.</param>
    public static string Note(ServerSlotView slot, string? next = null)
    {
        // How long a start takes so far is in the row's own column.
        var said = slot.State is ServerState.Ready or ServerState.Registering or ServerState.Stopping || slot.Note.StartsWith("booting", StringComparison.Ordinal);
        return said || slot.Note.Length == 0 ? (next is null ? "" : $"Changes to {next} when it restarts") : char.ToUpperInvariant(slot.Note[0]) + slot.Note[1..];
    }

    /// <summary>What to say after the build was changed in Settings, which restarts nothing.</summary>
    public static string StillRuns(int servers, string build) =>
        $"{(servers == 1 ? "A server still runs its old build. It changes" : $"{servers} servers still run their old build. They change")} to {build} at the next restart, or now with Restart all on Servers.";

    /// <summary>"Crashed 3 times, last at 14:32"; blank when it hasn't, or the player dismissed it.</summary>
    public static string Crashes(int count, GameCrash? last, DateTimeOffset now)
    {
        if (count == 0 || last is null)
        {
            return "";
        }

        var at = last.At.ToOffset(now.Offset);
        var when = at.Date == now.Date ? at.ToString("'at' HH:mm", CultureInfo.InvariantCulture) : at.ToString("'on' d MMMM 'at' HH:mm", CultureInfo.InvariantCulture);
        return $"{(count == 1 ? $"Crashed {when}" : $"Crashed {count} times, last {when}")}{(last.Hint is { } hint ? $". {hint}." : "")}";
    }

    public static bool TellsCrash(DateTimeOffset? toldAt, DateTimeOffset now) => toldAt is not { } told || now - told >= CrashQuiet;

    /// <summary>"2.4 GB", as Task Manager counts it.</summary>
    public static string Memory(long bytes) => bytes <= 0 ? ""
        : bytes < 1L << 30 ? $"{bytes >> 20} MB" : string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 30):0.0} GB");
}
