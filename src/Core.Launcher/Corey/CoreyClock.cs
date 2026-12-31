using System.Diagnostics;
using System.Windows.Threading;

namespace Core.Launcher;

/// <summary>Something that moves on Corey's stage: himself, confetti, the pet, the intro.</summary>
public interface IActor
{
    /// <summary>Brings it to <paramref name="now"/> (milliseconds) and says when it next has something to do; infinity = nothing.</summary>
    double Update(double now);
}

/// <summary>
/// The one timer behind everything on the stage. It sleeps until the next picture is due, and is stopped, its time standing
/// still, while <see cref="Running"/> is false.
/// </summary>
public sealed class CoreyClock
{
    private readonly List<IActor> _actors = [];
    private readonly Stopwatch _watch = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private double _extra;
    private bool _updating;

    public CoreyClock() => _timer.Tick += (_, _) => Update();

    public double Now => _watch.Elapsed.TotalMilliseconds + _extra;

    /// <summary>When something is next due; infinity while nothing is.</summary>
    public double Due { get; private set; } = double.PositiveInfinity;

    public bool Ticking => _timer.IsEnabled;

    /// <summary>How often it woke up, for the cost check.</summary>
    internal int Updates { get; private set; }

    public bool Running
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            if (value)
            {
                if (!ByHand)
                {
                    _watch.Start();
                }

                Update();
            }
            else
            {
                _watch.Stop();
                _timer.Stop();
            }
        }
    }

    /// <summary>For films: only <see cref="Skip"/> moves the time, however long a picture takes to draw.</summary>
    internal bool ByHand
    {
        get;
        set
        {
            field = value;
            if (value)
            {
                _watch.Stop();
            }
            else if (Running)
            {
                _watch.Start();
            }
        }
    }

    public void Add(IActor actor)
    {
        _actors.Add(actor);
        Update();
    }

    public void Remove(IActor actor) => _actors.Remove(actor);

    /// <summary>Something changed: look at every actor now.</summary>
    public void Update()
    {
        if (!Running || _updating)
        {
            return;
        }

        _updating = true;
        ++Updates;
        _timer.Stop();
        try
        {
            var now = Now;
            Due = double.PositiveInfinity;
            foreach (var actor in _actors.ToArray())
            {
                Due = Math.Min(Due, actor.Update(now));
            }

            if (double.IsFinite(Due))
            {
                _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(10, Due - Now));
                _timer.Start();
            }
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>For pictures and tests: time passes without waiting for it.</summary>
    internal void Skip(double ms)
    {
        var end = Now + ms;
        while (Running && Due < end)
        {
            _extra += Math.Max(1, Due - Now);
            Update();
        }

        _extra += Math.Max(0, end - Now);
        Update();
    }
}
