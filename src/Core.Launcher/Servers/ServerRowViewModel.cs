using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Servers;

namespace Core.Launcher;

/// <param name="pack">Packs the logs, a crash's own first.</param>
public sealed partial class ServerRowViewModel(ServerPool pool, Action<int> showLog, Action<string>? report = null, Action<IReadOnlyList<string>>? pack = null) : ObservableObject
{
    private GameCrash? _crash;

    /// <summary>Its last start failed without a crash: the row offers to report it.</summary>
    [ObservableProperty]
    public partial bool Failed { get; set; }

    [RelayCommand]
    private void Report() => report?.Invoke($"A server stopped: {(Note.Length > 0 ? Note : State)}");

    [ObservableProperty]
    public partial int Instance { get; set; }

    [ObservableProperty]
    public partial string State { get; set; } = "";

    [ObservableProperty]
    public partial Brush StateBrush { get; set; } = Brushes.Gray;

    /// <summary>What it waits for or why it failed; blank mostly.</summary>
    [ObservableProperty]
    public partial string Note { get; set; } = "";

    /// <summary>"Battle Royale, Fortnite 15.50".</summary>
    [ObservableProperty]
    public partial string Mode { get; set; } = "";

    [ObservableProperty]
    public partial string Build { get; set; } = "";

    /// <summary>How long it has run, or has been starting.</summary>
    [ObservableProperty]
    public partial string Running { get; set; } = "";

    [ObservableProperty]
    public partial string Memory { get; set; } = "";

    /// <summary>"Crashed 2 times, last at 14:32", until the player dismisses it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCrashed))]
    public partial string Crashes { get; set; } = "";

    public bool HasCrashed => Crashes.Length > 0;

    [ObservableProperty]
    public partial bool HasCrashLog { get; set; }

    [ObservableProperty]
    public partial bool CanRestart { get; set; }

    [ObservableProperty]
    public partial bool Booting { get; set; }

    /// <summary>"3 / 100 players" or "Empty" (Core-Launcher #10); blank when the backend doesn't say.</summary>
    [ObservableProperty]
    public partial string Players { get; set; } = "";

    /// <summary>Someone is playing on it.</summary>
    [ObservableProperty]
    public partial bool Occupied { get; set; }

    /// <summary>"UDP 7777, process 4020", for whoever looks for it in a router or in Task Manager.</summary>
    [ObservableProperty]
    public partial string? ProcessTip { get; set; }

    /// <summary>The UDP ports it answers on; empty until it is ready.</summary>
    public IReadOnlyList<int> Ports { get; set; } = [];

    /// <param name="memory">Its working set in bytes, or null to leave what the row says.</param>
    /// <param name="next">The other build it will host after its next start.</param>
    public void Update(ServerSlotView slot, SessionPlayers? players, string mode, string build, bool hosting, long? memory = null, string? next = null)
    {
        Instance = slot.Instance;
        (Mode, Build) = (mode, build);
        Ports = slot.Ports;
        Players = players?.Describe() ?? "";
        Occupied = players is { Current: > 0 };
        State = ServerTexts.State(slot, players?.Current ?? 0, hosting);
        StateBrush = MainViewModel.Brush(
            slot.State == ServerState.Ready ? "GoodBrush"
            : slot.Recovering || slot.Held || slot is { Failed: true, State: ServerState.Waiting } ? "BadBrush"
            : slot.State == ServerState.Waiting && slot.Restarts == 0 ? "IdleBrush" : "BusyBrush");
        Booting = slot.State is ServerState.Starting or ServerState.Registering;
        Note = ServerTexts.Note(slot, next);
        _crash = slot.LastCrash;
        Crashes = ServerTexts.Crashes(slot.Crashes, slot.LastCrash, DateTimeOffset.Now);
        HasCrashLog = slot.LastCrash is { Logs.Count: > 0 };
        Failed = slot.Failed && !HasCrashed;
        ProcessTip = slot.ProcessId is not { } pid ? null : slot.Ports.Count > 0 ? $"UDP {string.Join(", ", slot.Ports)}, process {pid}" : $"Process {pid}";
        Running = slot is { ProcessId: not null, Since: { } since } ? MainViewModel.Elapsed(since.UtcDateTime) : "";
        Memory = slot.ProcessId is null ? "" : memory is { } bytes ? ServerTexts.Memory(bytes) : Memory;
        CanRestart = slot.Held || (slot.ProcessId is not null && slot.State != ServerState.Stopping);
    }

    [RelayCommand]
    private void Restart() => pool.Restart(Instance);

    [RelayCommand]
    private void ViewLog() => showLog(Instance);

    /// <summary>Core's own log of the crash, which has the call stack; the engine's when there is none.</summary>
    [RelayCommand]
    private void OpenCrashLog()
    {
        if (_crash?.Logs.Where(File.Exists).OrderBy(log => Path.GetFileName(log).StartsWith("Server_", StringComparison.OrdinalIgnoreCase) ? 0
            : Path.GetFileName(log).StartsWith(EngineLog.Prefix, StringComparison.OrdinalIgnoreCase) ? 1 : 2).FirstOrDefault() is { } log)
        {
            MainViewModel.Open(log);
        }
    }

    [RelayCommand]
    private void SendCrashLogs() => pack?.Invoke(_crash?.Logs ?? []);

    [RelayCommand]
    private void DismissCrash() => pool.DismissCrash(Instance);
}
