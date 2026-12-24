using System.Diagnostics.CodeAnalysis;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Servers;

/// <summary>
/// What a server slot hosts: a build (by its name in the settings), whether in Battle Royale, and the playlist it alone
/// serves on a map of its own (<see cref="KnownBuilds.PlaylistServersOf"/>), null for the build's normal servers.
/// </summary>
public sealed record ServerAssignment(string Build, bool BattleRoyale, PlaylistServer? Playlist = null)
{
    public bool Same(ServerAssignment? other) =>
        SameMode(other) && string.Equals(other.Build, Build, StringComparison.OrdinalIgnoreCase);

    /// <summary>The same mode and playlist, on any build.</summary>
    public bool SameMode([NotNullWhen(true)] ServerAssignment? other) =>
        other is not null && other.BattleRoyale == BattleRoyale && other.Playlist == Playlist;
}

/// <summary>Players of a build waiting for a server none of the running ones can take (Core-Backend's GET /core/api/demand).</summary>
public sealed record BuildDemand(int Changelist, bool BattleRoyale, int Players);

/// <summary>A server to move to another build: slot <see cref="Instance"/>, from now on hosting <see cref="To"/>.</summary>
public sealed record ServerSwitch(int Instance, ServerAssignment From, ServerAssignment To);

/// <summary>
/// Which build each server slot hosts (Core-Launcher #18). The selected build keeps today's servers: Servers to keep
/// running (Save the World) and, on a build with Battle Royale, the Battle Royale servers after them, then on 10.40 and later The
/// Combine's server, on 12.00 and later Creative's and on 12.50 and later Party Royale's, each when it is on (<see cref="KnownBuilds.HostedPlaylistServers"/>). Every build with
/// Extra servers (Settings → Builds) gets that many more after those, whichever build is selected: Battle Royale on a
/// build that has it, otherwise Save the World. So with no extra servers anywhere nothing changes. Which server takes
/// each entry is <see cref="ServerSwitcher.Assign"/>'s.
/// </summary>
public static class ServerPlan
{
    public static IReadOnlyList<ServerAssignment> For(LauncherSettings settings)
    {
        var selected = settings.FindSelectedBuild();
        var name = selected?.Name ?? "";
        var plan = new List<ServerAssignment>();
        plan.AddRange(Enumerable.Repeat(new ServerAssignment(name, false), settings.Servers.Instances));
        if (selected is not null && KnownBuilds.HasBattleRoyale(selected.Changelist))
        {
            plan.AddRange(Enumerable.Repeat(new ServerAssignment(name, true), settings.Servers.BattleRoyaleInstances));
        }

        plan.AddRange(KnownBuilds.HostedPlaylistServers(settings.Servers, selected).Select(playlist => new ServerAssignment(name, true, playlist)));

        foreach (var build in settings.Builds.Where(build => build.ExtraServers > 0))
        {
            plan.AddRange(Enumerable.Repeat(new ServerAssignment(build.Name, KnownBuilds.HasBattleRoyale(build.Changelist)), build.ExtraServers));
        }

        return plan;
    }

    /// <summary>The warning for the first build planned to host Save the World without having it (<see cref="KnownBuilds.LacksSaveTheWorld"/>); null when there is none.</summary>
    public static string? SaveTheWorldWarning(LauncherSettings settings)
    {
        var names = For(settings).Where(entry => !entry.BattleRoyale).Select(entry => entry.Build).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return settings.Builds.FirstOrDefault(build => names.Contains(build.Name) && KnownBuilds.LacksSaveTheWorld(build)) is { } lacking
            ? KnownBuilds.SaveTheWorldMissing(lacking)
            : null;
    }

    /// <summary>
    /// The build players waiting for <paramref name="demand"/> need a server of: the first build in the settings with
    /// that changelist that can host. Null when there is none, so the demand is left to other PCs.
    /// </summary>
    public static ServerAssignment? Resolve(LauncherSettings settings, BuildDemand demand) =>
        settings.Builds.FirstOrDefault(build => build.Changelist == demand.Changelist && build.Changelist > 0 && KnownBuilds.CanHost(build)) is { } found
            ? new ServerAssignment(found.Name, demand.BattleRoyale && KnownBuilds.HasBattleRoyale(found.Changelist))
            : null;
}

/// <summary>
/// Which server slot hosts each entry of the plan, and moving an idle server to a build whose players wait for one
/// (Settings → Servers, "Switch idle servers to the builds players are on", Core-Launcher #18).
/// <para>
/// A slot is its own server: its number (its login and log) and its entry of the plan stay with it while the plan changes,
/// so turning on one more server of a mode adds a slot for it and leaves the running ones as they are (<see cref="Assign"/>,
/// Core-Launcher #27).
/// </para>
/// <para>
/// A server is idle once it has been ready with nobody in its session for <see cref="IdleFor"/>. A build gets one only
/// when none of its servers here is free or booting, and an idle server is never taken from a build that is waiting
/// itself. A moved server stays on its new build until players of another build need it, its own planned build included,
/// or the settings change. What a running server hosts is the build it was started on (<see cref="Started"/>): selecting
/// another build changes the plan, but a running server keeps its build until it restarts (Core-Launcher #23).
/// </para>
/// </summary>
public sealed class ServerSwitcher(TimeProvider time)
{
    /// <summary>How long a ready server has to be empty before it may move: a match's players take a few seconds to arrive.</summary>
    public static readonly TimeSpan IdleFor = TimeSpan.FromSeconds(30);

    // Each slot's entry of the plan, in the plan's order.
    private readonly List<PlannedSlot> _planned = [];
    private readonly Dictionary<int, ServerAssignment> _overrides = [];
    private readonly Dictionary<int, DateTimeOffset> _idleSince = [];
    private readonly Dictionary<int, ServerAssignment> _started = [];

    private sealed record PlannedSlot(int Instance, ServerAssignment Assignment);

    /// <summary>
    /// Gives every entry of <paramref name="plan"/> a slot and returns the slots' numbers, for the pool to keep. An entry
    /// keeps the slot it had; else it takes a slot whose running server hosts it; else one of the same mode still running
    /// another build (the selected build changed: it keeps that build until it restarts, Core-Launcher #23). A slot left
    /// without an entry goes, and an entry left without a slot gets a new one, numbered with the lowest number no running
    /// server of <paramref name="slots"/> (the pool's) has, so a server still stopping never shares its number or login.
    /// </summary>
    public IReadOnlyList<int> Assign(IReadOnlyList<ServerAssignment> plan, IReadOnlyList<ServerSlotView> slots)
    {
        var running = slots.Where(slot => slot.ProcessId is not null).Select(slot => slot.Instance).ToHashSet();
        ServerAssignment? Runs(int instance) => running.Contains(instance) ? _started.GetValueOrDefault(instance) : null;

        var unclaimed = _planned.OrderBy(slot => slot.Instance).ToList();
        var claimed = new int?[plan.Count];
        void Claim(Func<ServerAssignment, PlannedSlot, bool> fits)
        {
            for (var index = 0; index < plan.Count; ++index)
            {
                if (claimed[index] is null && unclaimed.FirstOrDefault(slot => fits(plan[index], slot)) is { } slot)
                {
                    claimed[index] = slot.Instance;
                    unclaimed.Remove(slot);
                }
            }
        }

        Claim((entry, slot) => entry.Same(slot.Assignment));
        Claim((entry, slot) => entry.Same(Runs(slot.Instance)));
        Claim((entry, slot) => entry.SameMode(Runs(slot.Instance) ?? slot.Assignment));

        foreach (var gone in unclaimed)
        {
            _overrides.Remove(gone.Instance);
            _idleSince.Remove(gone.Instance);
        }

        var taken = claimed.OfType<int>().Concat(running).ToHashSet();
        var next = 1;
        _planned.Clear();
        for (var index = 0; index < plan.Count; ++index)
        {
            if (claimed[index] is not { } instance)
            {
                while (!taken.Add(next))
                {
                    ++next;
                }

                instance = next;
            }

            _planned.Add(new PlannedSlot(instance, plan[index]));
        }

        return [.. _planned.Select(slot => slot.Instance).Order()];
    }

    /// <summary>Slot <paramref name="instance"/>'s entry of the plan, null for a slot outside it.</summary>
    private ServerAssignment? Planned(int instance) => _planned.FirstOrDefault(slot => slot.Instance == instance)?.Assignment;

    /// <summary>What slot <paramref name="instance"/> starts as: the build it was moved to, otherwise its entry of the plan.</summary>
    public ServerAssignment? Assignment(int instance) => _overrides.TryGetValue(instance, out var moved) ? moved : Planned(instance);

    public bool HasOverrides => _overrides.Count > 0;

    /// <summary>Slot <paramref name="instance"/>'s server was just started hosting <paramref name="hosts"/>.</summary>
    public void Started(int instance, ServerAssignment hosts) => _started[instance] = hosts;

    /// <summary>What <paramref name="slot"/> hosts now: the build and mode its running server was started on, otherwise its assignment.</summary>
    public ServerAssignment? Hosting(ServerSlotView slot) =>
        slot.ProcessId is not null && _started.TryGetValue(slot.Instance, out var started) ? started : Assignment(slot.Instance);

    /// <summary>Puts every server back on the plan (the settings changed, or switching was turned off).</summary>
    public void Clear()
    {
        _overrides.Clear();
        _idleSince.Clear();
    }

    /// <summary>
    /// The server to move now, if any: at most one a call, recorded as moved before it is returned (the caller restarts
    /// it). <paramref name="players"/> is a ready server's session's players, null when the backend doesn't say;
    /// <paramref name="resolve"/> names the build of a demand, or null when this PC can't host it.
    /// </summary>
    public ServerSwitch? Decide(IReadOnlyList<ServerSlotView> slots, Func<ServerSlotView, SessionPlayers?> players,
        IReadOnlyList<BuildDemand> demand, Func<BuildDemand, ServerAssignment?> resolve)
    {
        var now = time.GetUtcNow();
        var counts = new Dictionary<int, SessionPlayers?>();
        foreach (var slot in slots)
        {
            var count = slot.State == ServerState.Ready ? players(slot) : null;
            counts[slot.Instance] = count;
            if (slot.State == ServerState.Ready && count is { Current: 0 })
            {
                _idleSince.TryAdd(slot.Instance, now);
            }
            else
            {
                _idleSince.Remove(slot.Instance);
            }
        }

        var wanted = demand.Where(entry => entry.Players > 0).Select(resolve).OfType<ServerAssignment>().ToList();
        foreach (var target in wanted)
        {
            // A server of the build that is (re)starting, or ready and empty (or not counted), takes its players already.
            if (slots.Any(slot => target.Same(Hosting(slot)) && (slot.State != ServerState.Ready || counts[slot.Instance] is not { Current: > 0 })))
            {
                continue;
            }

            var candidate = slots
                .Where(slot => slot.State == ServerState.Ready && _idleSince.TryGetValue(slot.Instance, out var since) && now - since >= IdleFor)
                // A playlist's own server (The Combine's, Creative's, Party Royale's) stays on it: the backend's demand doesn't name playlists.
                .Where(slot => Hosting(slot) is { Playlist: null } current && !wanted.Any(current.Same))
                // A server moved off the build first goes back to it; otherwise the one of the plan's last entry, the least needed.
                .OrderByDescending(slot => target.Same(Planned(slot.Instance)))
                .ThenByDescending(slot => _planned.FindIndex(planned => planned.Instance == slot.Instance))
                .FirstOrDefault();
            if (candidate is null)
            {
                continue;
            }

            var from = Hosting(candidate)!;
            if (target.Same(Planned(candidate.Instance)))
            {
                _overrides.Remove(candidate.Instance);
            }
            else
            {
                _overrides[candidate.Instance] = target;
            }

            _idleSince.Remove(candidate.Instance);
            return new ServerSwitch(candidate.Instance, from, target);
        }

        return null;
    }
}
