using System.Diagnostics;
using System.Windows.Threading;

namespace Core.Launcher;

/// <summary>One-shot timers on the UI thread; the tests turn a clock of their own.</summary>
public interface IUiClock
{
    TimeSpan Now { get; }

    /// <summary>Runs <paramref name="action"/> once after <paramref name="wait"/>, unless the result is disposed first.</summary>
    IDisposable After(TimeSpan wait, Action action);
}

/// <param name="priority">Background gives way to drawing and input, which suits all but the music's fades: those would stutter.</param>
public sealed class UiClock(DispatcherPriority priority = DispatcherPriority.Background) : IUiClock
{
    private readonly Stopwatch _watch = Stopwatch.StartNew();

    public TimeSpan Now => _watch.Elapsed;

    public IDisposable After(TimeSpan wait, Action action) => new Shot(wait, action, priority);

    private sealed class Shot : IDisposable
    {
        private readonly DispatcherTimer _timer;

        public Shot(TimeSpan wait, Action action, DispatcherPriority priority)
        {
            _timer = new DispatcherTimer(priority) { Interval = wait > TimeSpan.Zero ? wait : TimeSpan.Zero };
            _timer.Tick += (_, _) =>
            {
                _timer.Stop();
                action();
            };
            _timer.Start();
        }

        public void Dispose() => _timer.Stop();
    }
}
