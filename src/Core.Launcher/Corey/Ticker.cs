using System.Diagnostics;
using System.Windows.Threading;

namespace Core.Launcher;

/// <summary>
/// A clock for something that moves for a while: about 30 times a second while it runs, no timer at all when it doesn't. A
/// pause or a hitch doesn't make it jump: no step is longer than 100 ms.
/// </summary>
internal sealed class Ticker
{
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _step = new();
    private readonly Action<double> _tick;

    public Ticker(Action<double> tick)
    {
        _tick = tick;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) =>
        {
            var step = Math.Min(100, _step.Elapsed.TotalMilliseconds);
            _step.Restart();
            _tick(step);
        };
    }

    public bool Running
    {
        get => _timer.IsEnabled;
        set
        {
            if (value != _timer.IsEnabled)
            {
                _step.Restart();
                _timer.IsEnabled = value;
            }
        }
    }
}
