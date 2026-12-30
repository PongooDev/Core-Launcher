using System.Globalization;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <param name="Id">A look of corey.json, or <see cref="Wardrobe.Llama"/>.</param>
/// <param name="How">How to get it, while it isn't his.</param>
/// <param name="When">A holiday's days, "Christmas: 15 to 26 December"; null for the rest.</param>
public sealed record WardrobeItem(string Id, string Name, bool Owned, bool Worn, int Days, string How, string? When = null);

/// <summary>
/// What Corey wears: the selected build's season look, or outfits the player picked from those he was given. Which looks
/// there are, and when each is his, is in corey.json; a new season needs nothing here.
/// </summary>
public sealed class Wardrobe
{
    /// <summary>The pet: among the gifts, but it walks by itself.</summary>
    public const string Llama = "llama";

    /// <summary>What his secret gives. Not shown before it is found.</summary>
    public const string Secret = "birthday";

    private static readonly Version SecondSeason = new(1, 11);

    private readonly LookStore _look;
    private readonly Func<Version?> _build;
    private readonly TimeProvider _time;
    private DateOnly? _looked;

    public Wardrobe(LookStore look, Func<Version?> build, TimeProvider? time = null)
    {
        (_look, _build, _time) = (look, build, time ?? TimeProvider.System);
        look.Changed += Refresh;
        Refresh();
    }

    /// <summary>Pieces from corey.json.</summary>
    public IReadOnlyList<string> Pieces { get; private set; } = [];

    /// <summary>What he does in it now and then.</summary>
    public string Idle { get; private set; } = "idle";

    /// <summary>The selected build's own look; "plain" for a build or season without one.</summary>
    public string Season => SeasonLook(_build());

    public event Action? Changed;

    /// <summary>
    /// The season a build belongs to. The version's first number says it, except in the first year: 1.11 opened Season 2.
    /// </summary>
    public static int SeasonOf(Version version) => version.Major == 1 && version >= SecondSeason ? 2 : version.Major;

    public static string SeasonLook(Version? build) =>
        build is not null && Looks.FirstOrDefault(look => look.Value.Season == SeasonOf(build)) is { Key: { } id } ? id : "plain";

    /// <summary>Whether a holiday look's days include this one.</summary>
    public static bool IsOn(SpriteLook look, DateOnly day)
    {
        if (look.Easter is { } around)
        {
            return Math.Abs(day.DayNumber - Easter(day.Year).DayNumber) <= around;
        }

        var today = day.ToString("MM-dd", CultureInfo.InvariantCulture);
        return Within(look.From, look.To) || Within(look.AgainFrom, look.AgainTo);

        bool Within(string? from, string? to)
        {
            if (from is null || to is null)
            {
                return false;
            }

            var (after, before) = (string.CompareOrdinal(today, from) >= 0, string.CompareOrdinal(today, to) <= 0);
            return string.CompareOrdinal(from, to) <= 0 ? after && before : after || before;
        }
    }

    /// <summary>A holiday look's days, "15 to 26 December"; Easter's are the next ones. Null for a look without any.</summary>
    internal static string? Dates(SpriteLook look, DateOnly today)
    {
        if (look.Easter is { } around)
        {
            var day = Easter(today.Year);
            day = today > day.AddDays(around) ? Easter(today.Year + 1) : day;
            return Text(day.AddDays(-around), day.AddDays(around));
        }

        if (look.From is null || look.To is null)
        {
            return null;
        }

        var once = Text(Day(look.From), Day(look.To));
        return look.AgainFrom is null || look.AgainTo is null ? once : $"{once} and {Text(Day(look.AgainFrom), Day(look.AgainTo))}";

        static string Text(DateOnly from, DateOnly to) => $"{from.ToString(from.Month == to.Month ? "%d" : "d MMMM", CultureInfo.InvariantCulture)} to {to.ToString("d MMMM", CultureInfo.InvariantCulture)}";

        static DateOnly Day(string text) => DateOnly.ParseExact(text, "MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>Everything the wardrobe shows, in corey.json's order, the llama last.</summary>
    public IReadOnlyList<WardrobeItem> Items()
    {
        var look = _look.Current;
        var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
        var items = Looks.Where(entry => entry.Value.Group is "streak" or "holiday" && (entry.Key != Secret || look.Unlocked.Contains(Secret)))
            .Select(entry => new WardrobeItem(entry.Key, entry.Value.Name, look.Unlocked.Contains(entry.Key), !look.MatchSeason && look.Outfit.Contains(entry.Key),
                entry.Value.Days ?? 0, entry.Value.Days is { } days ? $"Play {days} days in a row" : Dates(entry.Value, today) is { } dates ? $"{Occasion(entry.Key)}: open the launcher from {dates}" : "",
                Dates(entry.Value, today) is { } when ? $"{Occasion(entry.Key)}: {when}" : null))
            .ToList();
        var pet = Streak.Gifts.First(gift => gift.Gift == Llama).Days;
        items.Add(new WardrobeItem(Llama, "Llama", look.Unlocked.Contains(Llama), look.Unlocked.Contains(Llama) && look.Pet, pet, $"Play {pet} days in a row"));
        return items;
    }

    /// <summary>
    /// Puts something of his on, or takes it off again. What sits in the same place goes: a crown and a cap don't, a crown
    /// and a cape do go together. Picking ends following the season.
    /// </summary>
    public void Choose(string id)
    {
        if (!_look.Current.Unlocked.Contains(id))
        {
            return;
        }

        if (id == Llama)
        {
            _look.Change(look => look.Pet = !look.Pet);
        }
        else if (Looks.TryGetValue(id, out var chosen))
        {
            _look.Change(look =>
            {
                var worn = look.MatchSeason ? [] : look.Outfit.ToList();
                if (!worn.Remove(id))
                {
                    var slots = Slots(chosen);
                    worn.RemoveAll(other => !Looks.TryGetValue(other, out var there) || Slots(there).Overlaps(slots));
                    worn.Add(id);
                }

                (look.Outfit, look.MatchSeason) = (worn, false);
            });
        }
    }

    public void MatchSeason(bool on) => _look.Change(look => look.MatchSeason = on);

    /// <summary>Gives him the outfit of a holiday that is on; the ones that are new. Looks once a day.</summary>
    public IReadOnlyList<string> GiveToday()
    {
        var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
        if (_looked == today)
        {
            return [];
        }

        _looked = today;
        string[] gifts = [.. Looks.Where(entry => entry.Value.Group == "holiday" && !_look.Current.Unlocked.Contains(entry.Key) && IsOn(entry.Value, today)).Select(entry => entry.Key)];
        if (gifts.Length > 0)
        {
            _look.Change(look => look.Unlocked.AddRange(gifts));
        }

        return gifts;
    }

    /// <summary>The build or the choice changed.</summary>
    public void Refresh()
    {
        var look = _look.Current;
        SpriteLook[] worn = look.MatchSeason
            ? [Looks[Season]]
            : [.. look.Outfit.Where(id => look.Unlocked.Contains(id) && Looks.ContainsKey(id)).Select(id => Looks[id])];
        string[] pieces = [.. worn.SelectMany(part => part.Pieces).Distinct()];
        var idle = worn.Select(part => part.Idle).LastOrDefault(name => name != "idle") ?? "idle";
        if (!pieces.SequenceEqual(Pieces) || idle != Idle)
        {
            (Pieces, Idle) = (pieces, idle);
            Changed?.Invoke();
        }
    }

    private static Dictionary<string, SpriteLook> Looks => CoreySheet.Shared.Looks;

    private static HashSet<string> Slots(SpriteLook look) => [.. look.Pieces.Select(piece => CoreySheet.Shared.Pieces[piece].Slot)];

    private static string Occasion(string id) => id switch
    {
        "newyear" => "New Year",
        "valentine" => "Valentine's Day",
        "easter" => "Easter",
        "summer" => "Summer",
        "halloween" => "Halloween",
        "winterfest" => "Christmas",
        _ => Looks[id].Name,
    };

    /// <summary>Easter Sunday of the Gregorian calendar (Meeus, Jones and Butcher).</summary>
    internal static DateOnly Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100;
        var h = (19 * a + b - b / 4 - (b - (b + 8) / 25 + 1) / 3 + 15) % 30;
        var l = (32 + 2 * (b % 4) + 2 * (c / 4) - h - c % 4) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var days = h + l - 7 * m + 114;
        return new DateOnly(year, days / 31, days % 31 + 1);
    }
}
