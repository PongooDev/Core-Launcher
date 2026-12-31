using System.Runtime.InteropServices;

namespace Core.Launcher;

/// <summary>
/// Whether the games started here have a window yet: the one thing that tells loading from playing. A game takes up to a
/// minute or more until then. Windows says when a window appears, so nothing here runs meanwhile.
/// </summary>
public sealed partial class GameWindows(Func<int, bool>? hasWindow = null, Func<int, Action, IDisposable?>? listen = null, TimeProvider? time = null)
{
    /// <summary>What everything says while a game loads.</summary>
    public const string LoadingText = "Loading Fortnite…";

    /// <summary>After this a game counts as there even if its window was never found.</summary>
    public static readonly TimeSpan GivesUp = TimeSpan.FromMinutes(5);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Func<int, bool> _hasWindow = hasWindow ?? HasWindow;
    private readonly Func<int, Action, IDisposable?> _listen = listen ?? Listen;
    private readonly Dictionary<int, (IDisposable? Listening, long Since)> _waiting = [];
    private readonly HashSet<int> _shown = [];
    private (bool Loading, bool Playing)? _pretends;

    /// <summary>A game was started and none has a window yet.</summary>
    public bool Loading { get; private set; }

    /// <summary>A game's window is there.</summary>
    public bool Playing => _pretends?.Playing ?? _shown.Count > 0;

    /// <summary>A window came up. On the thread that called <see cref="Follow"/>.</summary>
    public event Action? Appeared;

    public bool IsShown(int game) => _shown.Contains(game);

    /// <summary>For the pictures: a start without a game.</summary>
    internal void Pretend(bool loading, bool playing) => (_pretends, Loading) = ((loading, playing), loading);

    /// <param name="starting">Play was pressed and its game has no process yet.</param>
    /// <param name="games">The processes of the games that run now.</param>
    public void Follow(bool starting, IReadOnlyCollection<int> games)
    {
        _shown.IntersectWith(games);
        foreach (var gone in _waiting.Keys.Except(games).ToArray())
        {
            Forget(gone);
        }

        foreach (var game in games)
        {
            if (!_shown.Contains(game) && !_waiting.ContainsKey(game))
            {
                _waiting[game] = (_listen(game, () => Look(game)), _time.GetTimestamp());
            }

            // Also each time somebody asks: Windows may refuse to tell.
            if (_waiting.TryGetValue(game, out var wait) && (_hasWindow(game) || _time.GetElapsedTime(wait.Since) >= GivesUp))
            {
                Show(game);
            }
        }

        Loading = _pretends?.Loading ?? (!Playing && (starting || games.Count > 0));
    }

    private void Look(int game)
    {
        if (_waiting.ContainsKey(game) && _hasWindow(game))
        {
            Show(game);
            Loading = false;
            Appeared?.Invoke();
        }
    }

    private void Show(int game)
    {
        Forget(game);
        _shown.Add(game);
    }

    private void Forget(int game)
    {
        _waiting.Remove(game, out var wait);
        wait.Listening?.Dispose();
    }

    // ---- Windows

    private const uint EVENT_OBJECT_SHOW = 0x8002, WINEVENT_OUTOFCONTEXT = 0, GW_OWNER = 4;

    /// <summary>
    /// What a game may show before its own window ("UnrealWindow"): a console, the engine's splash picture, a message box. It
    /// still loads then.
    /// </summary>
    internal static bool IsGameWindow(ReadOnlySpan<char> name) => name is not ("ConsoleWindowClass" or "SplashScreenClass" or "#32770");

    /// <summary>A window of its own on the screen.</summary>
    private static bool HasWindow(int process)
    {
        var found = false;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner == process && IsWindowVisible(window) && GetWindow(window, GW_OWNER) == 0)
            {
                Span<char> name = stackalloc char[64];
                found = IsGameWindow(name[..GetClassName(window, name, name.Length)]);
            }

            return !found;
        }, 0);
        return found;
    }

    /// <summary>Needs a thread with a message loop.</summary>
    private static IDisposable? Listen(int process, Action shown)
    {
        WinEvent callback = (_, _, window, id, _, _, _) =>
        {
            if (window != 0 && id == 0)
            {
                shown();
            }
        };
        var hook = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, 0, callback, (uint)process, 0, WINEVENT_OUTOFCONTEXT);
        return hook == 0 ? null : new Listening(hook, callback);
    }

    /// <summary>Keeps the callback alive as long as Windows may call it.</summary>
    private sealed class Listening(nint hook, WinEvent callback) : IDisposable
    {
        public void Dispose()
        {
            UnhookWinEvent(hook);
            GC.KeepAlive(callback);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void WinEvent(nint hook, uint type, nint window, int id, int child, uint thread, uint time);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool WindowFound(nint window, nint state);

    [LibraryImport("user32.dll")]
    private static partial nint SetWinEventHook(uint first, uint last, nint module, WinEvent callback, uint process, uint thread, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWinEvent(nint hook);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumWindows(WindowFound found, nint state);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint which);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetClassName(nint window, Span<char> name, int size);
}
