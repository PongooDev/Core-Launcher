namespace Core.Launcher.Tests;

/// <summary>A clock the test turns by hand; what is due runs in order.</summary>
internal sealed class FakeClock : IUiClock
{
    private readonly List<Shot> _shots = [];

    public TimeSpan Now { get; private set; }

    public int Waiting => _shots.Count;

    public IDisposable After(TimeSpan wait, Action action)
    {
        var shot = new Shot(this, Now + (wait > TimeSpan.Zero ? wait : TimeSpan.Zero), action);
        _shots.Add(shot);
        return shot;
    }

    public void Turn(double seconds)
    {
        var end = Now + TimeSpan.FromSeconds(seconds);
        while (_shots.Where(shot => shot.Due <= end).MinBy(shot => shot.Due) is { } next)
        {
            _shots.Remove(next);
            Now = next.Due > Now ? next.Due : Now;
            next.Action();
        }

        Now = end;
    }

    /// <summary>Nothing runs for so long; then what became due, once.</summary>
    public void Skip(double seconds)
    {
        Now += TimeSpan.FromSeconds(seconds);
        foreach (var due in _shots.Where(shot => shot.Due <= Now).ToArray())
        {
            _shots.Remove(due);
            due.Action();
        }
    }

    private sealed record Shot(FakeClock Clock, TimeSpan Due, Action Action) : IDisposable
    {
        public void Dispose() => Clock._shots.Remove(this);
    }
}
