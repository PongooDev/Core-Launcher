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

    private sealed record Shot(FakeClock Clock, TimeSpan Due, Action Action) : IDisposable
    {
        public void Dispose() => Clock._shots.Remove(this);
    }
}
