using Core.Launcher.Hosting.Components;
using Microsoft.Extensions.Time.Testing;

namespace Core.Launcher.Tests;

public sealed class BackgroundUpdatesTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));
    private bool _inUse, _outdated;
    private int _checks, _putIn;

    private BackgroundUpdates Create(Func<Task>? check = null) => new(_time)
    {
        InUse = () => _inUse,
        Outdated = () => _outdated,
        Check = check ?? (() =>
        {
            ++_checks;
            return Task.CompletedTask;
        }),
        PutIn = () =>
        {
            ++_putIn;
            _outdated = false;
            return Task.CompletedTask;
        },
    };

    private void Run(BackgroundUpdates updates, TimeSpan time)
    {
        for (var second = 0; second < time.TotalSeconds; ++second)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            updates.Tick();
        }
    }

    [Fact]
    public void AnOpenLauncherChecksEveryHalfHourButNotDuringAMatch()
    {
        var updates = Create();
        Run(updates, TimeSpan.FromMinutes(29));
        Assert.Equal(0, _checks);
        Run(updates, TimeSpan.FromMinutes(62));
        Assert.Equal(3, _checks);

        _inUse = true;
        Run(updates, TimeSpan.FromHours(2));
        Assert.Equal(3, _checks);
        // Overdue: right after the match.
        _inUse = false;
        updates.Tick();
        Assert.Equal(4, _checks);
    }

    [Fact]
    public void WhatWasInstalledIsPutToUseOnceNobodyHasPlayedForAMinute()
    {
        var updates = Create();
        (_inUse, _outdated) = (true, true);
        Run(updates, TimeSpan.FromMinutes(5));
        Assert.Equal(0, _putIn);

        _inUse = false;
        Run(updates, TimeSpan.FromSeconds(50));
        _inUse = true;
        updates.Tick();
        _inUse = false;
        Run(updates, TimeSpan.FromSeconds(50));
        Assert.Equal(0, _putIn);
        Run(updates, TimeSpan.FromSeconds(20));
        Assert.Equal(1, _putIn);
    }

    [Fact]
    public void OneThingAtATime()
    {
        var checking = new TaskCompletionSource();
        var updates = Create(() =>
        {
            ++_checks;
            return checking.Task;
        });
        Run(updates, TimeSpan.FromMinutes(31));
        _outdated = true;
        Run(updates, TimeSpan.FromMinutes(40));
        Assert.True(updates.Working);
        Assert.Equal((1, 0), (_checks, _putIn));
        checking.SetResult();
        updates.Tick();
        Assert.Equal((1, 1), (_checks, _putIn));
    }
}
