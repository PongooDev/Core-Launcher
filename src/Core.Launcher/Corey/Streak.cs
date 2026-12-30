using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>
/// Days in a row, counted when a game client really runs. A day is the PC's local date. Outfits are given for good, so a
/// lost streak takes nothing away.
/// </summary>
public sealed class Streak : IStreak
{
    /// <summary>What a streak gives: looks from corey.json, and the pet.</summary>
    public static readonly (int Days, string Gift)[] Gifts = [(3, "streak3"), (7, "streak7"), (14, "streak14"), (30, "streak30"), (60, "llama")];

    private readonly LookStore _look;
    private readonly TimeProvider _time;

    public Streak(LookStore look, TimeProvider? time = null)
    {
        _look = look;
        _time = time ?? TimeProvider.System;
    }

    public int Days => _look.Current.StreakDay is { } last && last >= Day.AddDays(-1) ? _look.Current.StreakDays : 0;

    public int Best => Math.Max(_look.Current.BestStreak, _look.Current.StreakDays);

    // A date ahead of today is a clock that was put back or a flight west: that day has been counted.
    public bool Today => _look.Current.StreakDay is { } last && last >= Day;

    public event Action? Changed;

    /// <summary>What just happened, for Corey: grew, lost, or a gift (its name).</summary>
    public event Action<CoreyNews, string>? News;

    private DateOnly Day => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    public void GameStarted()
    {
        if (Today)
        {
            if (_look.Current.StreakDay > Day.AddDays(1))
            {
                // The clock had been far ahead: without this no day would count until then.
                _look.Change(look => look.StreakDay = Day);
            }

            return;
        }

        var days = Days + 1;
        var gifts = Gifts.Where(gift => gift.Days <= days && !_look.Current.Unlocked.Contains(gift.Gift)).Select(gift => gift.Gift).ToArray();
        _look.Change(look =>
        {
            (look.StreakDays, look.StreakDay, look.BestStreak) = (days, Day, Math.Max(look.BestStreak, days));
            look.Unlocked.AddRange(gifts);
        });
        Changed?.Invoke();
        News?.Invoke(CoreyNews.StreakGrew, days.ToString());
        foreach (var gift in gifts)
        {
            News?.Invoke(CoreyNews.OutfitUnlocked, gift);
        }
    }

    /// <summary>At the start: a streak that ended since is put away and told once.</summary>
    public void Check()
    {
        var had = _look.Current.StreakDays;
        if (had == 0 || Days > 0)
        {
            return;
        }

        _look.Change(look =>
        {
            look.BestStreak = Math.Max(look.BestStreak, had);
            look.StreakDays = 0;
        });
        Changed?.Invoke();
        if (had > 1)
        {
            News?.Invoke(CoreyNews.StreakLost, had.ToString());
        }
    }
}
