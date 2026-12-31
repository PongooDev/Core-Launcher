using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Core.Launcher.Hosting;

namespace Core.Launcher;

public partial class App : Application
{
    private const string SingleName = @"Local\Core-Launcher";
    private static readonly TimeSpan PreviousExitTimeout = TimeSpan.FromSeconds(30);

    private Mutex? _single;
    private LauncherHost? _host;
    private string[] _args = [];

    protected override async void OnStartup(StartupEventArgs e)
    {
        _args = e.Args;
        var softwareRendering = ShouldUseSoftwareRendering(_args);
        if (softwareRendering)
        {
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        }

        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        _single = new Mutex(true, SingleName, out var first);
        if (!first && Option("--snapshot") is null)
        {
            MessageDialog.Tell(null, "Already open", "Core Launcher is already running.");
            Shutdown();
            return;
        }

        try
        {
            await StartAsync(softwareRendering);
        }
        catch (Exception exception) when (MainWindow is not Core.Launcher.MainWindow { IsVisible: true })
        {
            // ShutdownMode is OnExplicitShutdown: without this the launcher ran on without a window, and every later start
            // said that it is already running.
            _host?.Log.Write($"Couldn't start: {exception}");
            MessageDialog.Tell(null, "Core Launcher can't start", StartFailure(exception, DataFolder().Root), bad: true);
            Shutdown();
        }
    }

    /// <summary>Why the launcher can't start; nearly always its data folder, which it can't do without.</summary>
    internal static string StartFailure(Exception exception, string folder) => exception is IOException or UnauthorizedAccessException
        ? $"Core Launcher can't use its folder {folder}: {Explain.Why(exception)}."
        : $"Core Launcher couldn't start: {Explain.Why(exception)}.";

    private async Task StartAsync(bool softwareRendering)
    {
        await WaitForPreviousAsync();
        // The window needs all of this, and none of it needs the window's thread, which meanwhile opens Windows' drawing (about 0.2 s).
        _ = Task.Run(() => (CoreySheet.Shared, HelpData.Shared));
        var making = Task.Run(() => new LauncherHost(DataFolder()));
        new DrawingVisual().RenderOpen().Close();
        var host = await making;
        _host = host;

        // An exception on a background thread (the server pool's timer, the backend's pipe) never reaches the
        // dispatcher's handler and kills the process silently: v1.4.0's crash left nothing in Launcher.log.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogBackgroundCrash(_host, e.ExceptionObject);

        // --snapshot <folder> draws every page to a PNG and exits, without a window or a running backend (Snapshots.cs).
        if (Option("--snapshot") is { } snapshotFolder)
        {
            var model = new MainViewModel(host);
            var hostingPreview = _args.Any(arg => arg.Equals("--snapshot-hosting", StringComparison.OrdinalIgnoreCase));
            Snapshots.Write(new MainWindow(model), model, Path.GetFullPath(snapshotFolder), Option("--snapshot-filter") ?? "", hostingPreview);
            await host.DisposeAsync();
            Shutdown();
            return;
        }

        if (softwareRendering)
        {
            host.Log.Write(IsWine() ? "Running under Wine: software rendering active" : "Software rendering active");
        }

        if (!host.Settings.SetupComplete && new SetupWindow(new SetupViewModel(host)).ShowDialog() != true)
        {
            await host.DisposeAsync();
            Shutdown();
            return;
        }

        host.Update.UpdatedTo = Option("--updated");
        host.Update.Restart = (executable, tag) => Dispatcher.InvokeAsync(() => RestartAfterUpdate(executable, tag)).Task;
        host.Start();
        var window = new MainWindow(new MainViewModel(host));
        if (_args.Contains("--minimized", StringComparer.OrdinalIgnoreCase))
        {
            window.WindowState = WindowState.Minimized;
        }

        window.Closed += (_, _) => Shutdown();
        MainWindow = window;
        window.Show();
        // Only the app shows a Discord activity: the tests' hosts never start it.
        host.RichPresence.Start();
    }

    /// <summary>
    /// Starts the updated exe and closes this one. The new launcher gets <c>--after &lt;pid&gt;</c> and waits for this
    /// process to exit, so the backend's port and the game processes are free before it starts its own;
    /// <c>--updated &lt;tag&gt;</c> keeps it from installing the same release once more, and <c>--minimized</c> from coming
    /// up over what the player does meanwhile.
    /// </summary>
    private void RestartAfterUpdate(string executable, string tag)
    {
        _single?.ReleaseMutex();
        _single?.Dispose();
        _single = null;

        var info = new ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (var argument in WithoutOption([.. WithoutOption(_args, "--after")], "--updated").Where(argument => !argument.Equals("--minimized", StringComparison.OrdinalIgnoreCase)))
        {
            info.ArgumentList.Add(argument);
        }

        if (MainWindow.WindowState == WindowState.Minimized)
        {
            info.ArgumentList.Add("--minimized");
        }

        info.ArgumentList.Add("--updated");
        info.ArgumentList.Add(tag);
        info.ArgumentList.Add("--after");
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        try
        {
            Process.Start(info);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // This launcher runs on, still as the only one.
            _single = new Mutex(true, SingleName, out _);
            throw;
        }

        ((MainWindow)MainWindow).CloseWithoutAsking();
    }

    private async Task WaitForPreviousAsync()
    {
        if (Option("--after") is not { } text || !int.TryParse(text, out var processId))
        {
            return;
        }

        try
        {
            using var previous = Process.GetProcessById(processId);
            using var timeout = new CancellationTokenSource(PreviousExitTimeout);
            await previous.WaitForExitAsync(timeout.Token);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or OperationCanceledException)
        {
        }
    }

    /// <summary>A file of this name beside the exe keeps everything in <c>data</c> beside it: a copy to try out, or one on a stick.</summary>
    private const string OwnFolderMarker = "own-data-folder.txt";

    private LauncherPaths DataFolder()
    {
        if (Option("--data") is { } folder)
        {
            return new LauncherPaths(Path.GetFullPath(folder));
        }

        return Path.GetDirectoryName(Environment.ProcessPath) is { } beside && File.Exists(Path.Combine(beside, OwnFolderMarker))
            ? new LauncherPaths(Path.Combine(beside, "data"))
            : LauncherPaths.Default;
    }

    /// <summary><c>--data &lt;folder&gt;</c> keeps settings, downloads and logs in that folder instead of %LOCALAPPDATA%\Core-Launcher.</summary>
    private string? Option(string name)
    {
        var index = Array.FindIndex(_args, arg => arg.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < _args.Length ? _args[index + 1] : null;
    }

    private static IEnumerable<string> WithoutOption(string[] args, string name)
    {
        for (var index = 0; index < args.Length; ++index)
        {
            if (args[index].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                ++index;
                continue;
            }

            yield return args[index];
        }
    }

    private static bool ShouldUseSoftwareRendering(string[] args)
    {
        if (Array.Exists(args, arg => arg.Equals("--software-rendering", StringComparison.OrdinalIgnoreCase)) ||
            Environment.GetEnvironmentVariable("CORE_LAUNCHER_SOFTWARE_RENDERING") == "1")
        {
            return true;
        }

        return IsWine();
    }

    private static bool IsWine()
    {
        if (NativeLibrary.TryLoad("ntdll.dll", out var handle))
        {
            try
            {
                return NativeLibrary.TryGetExport(handle, "wine_get_version", out _);
            }
            finally
            {
                NativeLibrary.Free(handle);
            }
        }

        return false;
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _host?.Log.Write($"Unhandled: {e.Exception}");
        MessageDialog.Tell(MainWindow, "Something went wrong", e.Exception.Message, bad: true);
        e.Handled = true;
    }

    /// <summary>
    /// Writes a background thread's death to the launcher's log. The dispatcher's handler never sees it, and v1.4.0's
    /// crash left nothing in Launcher.log for exactly that reason.
    /// </summary>
    internal static void LogBackgroundCrash(LauncherHost? host, object? exception)
    {
        try
        {
            host?.Log.Write($"Unhandled on a background thread: {exception}");
        }
        catch
        {
            // The log is the last thing that can fail on the way down.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _single?.Dispose();
        base.OnExit(e);
    }
}
