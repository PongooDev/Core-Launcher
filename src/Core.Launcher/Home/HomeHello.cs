using System.Collections.Specialized;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Discord;
using Core.Launcher.Hosting.Servers;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher;

/// <summary>One of Home's cards: a build to go back to, or (<see cref="Build"/> empty) the way to add one.</summary>
public sealed partial class BuildCard(string build, string title, string detail, string look) : ObservableObject
{
    public string Build { get; } = build;

    /// <summary>The season's name; the build's own name when it has no season.</summary>
    public string Title { get; } = title;

    public string Detail { get; } = detail;

    /// <summary>What Corey wears on it, from corey.json.</summary>
    public string Look { get; } = look;

    public bool Adds => Build.Length == 0;

    /// <summary>"Played yesterday"; empty when the launcher doesn't know.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Says))]
    [NotifyPropertyChangedFor(nameof(Info))]
    public partial string Played { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Says))]
    public partial bool Chosen { get; set; }

    /// <summary>"14.60 · Played yesterday".</summary>
    public string Info => string.Join(" · ", new[] { Detail, Played }.Where(part => part.Length > 0));

    /// <summary>For a screen reader.</summary>
    public string Says => string.Join(", ", new[] { Title, Detail, Played, Chosen ? "chosen" : "" }.Where(part => part.Length > 0));
}

/// <summary>What the greeting's second line is made from.</summary>
public sealed record HelloFacts(bool HasBuild, bool Playing, bool NeedsFix, PlayerStats? LastGame, int StreakDays, bool PlayedToday, int ServersReady, bool Loading = false);

/// <summary>
/// Home's upper left: a greeting with one line that is true right now, and the builds played last. It has no clock: it
/// looks again when the launcher's own state changes and when the player comes back to the window.
/// </summary>
public sealed partial class HomeHello : ObservableObject
{
    /// <summary>Never more cards than this, however wide the window is.</summary>
    public const int Most = 3;

    private readonly LauncherParts _parts;
    private readonly MainViewModel _model;
    private readonly TimeProvider _time;
    private readonly string? _first;
    private List<BuildCard> _cards = [];
    private (PlayerStats? Stats, string Player, bool Remote) _before;
    private PlayerStats? _lastGame;
    private bool _due;

    public HomeHello(LauncherParts parts, MainViewModel model, TimeProvider? time = null)
    {
        (_parts, _model, _time) = (parts, model, time ?? TimeProvider.System);
        // Until builds have been played with this launcher, the chosen one is the best guess at the last one.
        _first = model.SelectedBuild?.Name;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.SelectedBuild) or nameof(MainViewModel.PlayerName) or nameof(MainViewModel.AnyClientRunning) or nameof(MainViewModel.GameLoading)
                or nameof(MainViewModel.ServersSummary) or nameof(MainViewModel.FixVisible))
            {
                Soon();
            }
        };
        ((INotifyCollectionChanged)model.Builds).CollectionChanged += (_, _) => Soon();
        parts.Look.Changed += Soon;
        parts.Activity.Changed += Soon;
        parts.Activity.GameStarted += OnGameStarted;
        parts.Activity.GameEnded += () => _ = OnGameEndedAsync();
        Refresh();
    }

    [ObservableProperty]
    public partial string Greeting { get; set; } = "";

    [ObservableProperty]
    public partial string Line { get; set; } = "";

    /// <summary>Over the cards.</summary>
    [ObservableProperty]
    public partial string Heading { get; set; } = "";

    /// <summary>The cards that fit; empty when there is no room for them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCards))]
    public partial IReadOnlyList<BuildCard> Cards { get; set; } = [];

    public bool HasCards => Cards.Count > 0;

    /// <summary>Corey stands on the cards.</summary>
    [ObservableProperty]
    public partial bool ShowsCorey { get; set; }

    /// <summary>How many cards the page has room for.</summary>
    public int Room
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Cards = [.. _cards.Take(value)];
            }
        }
    }

    [RelayCommand]
    private void Choose(BuildCard card)
    {
        if (card.Adds)
        {
            _model.OpenBuildsCommand.Execute(null);
        }
        else if (_model.CanChangeBuild && _model.Builds.FirstOrDefault(build => build.Name == card.Build) is { } build)
        {
            _model.SelectedBuild = build;
        }
    }

    internal void Refresh()
    {
        _due = false;
        var look = _parts.Look.Current;
        ShowsCorey = look is { Corey: true, CoreyOnBuilds: true };
        var played = look.LastPlayed;
        var newHere = played.Count == 0 && _model.Builds.Count <= 1 && _parts.Streak.Best == 0 && !_parts.State.JustUpdated;
        Greeting = Greet(_model.PlayerName, newHere);
        Line = Say(new HelloFacts(_model.SelectedBuild is not null, _model.AnyClientRunning, _model.FixVisible, _lastGame, _parts.Streak.Days, _parts.Streak.Today,
            _model.Host.Servers.Enabled ? _model.Host.Servers.Slots.Count(slot => slot.State == ServerState.Ready) : 0, _model.GameLoading));

        Heading = _model.Builds.Count == 0 ? "Start here" : played.Count == 0 ? "Your builds" : "Jump back in";
        var builds = Order([.. _model.Builds], played, _first).Take(Most).ToArray();
        // The same builds keep their cards, and with them the keyboard's focus.
        if (_cards.Count == 0 || !builds.Select(build => build.Name).SequenceEqual(_cards.Where(card => !card.Adds).Select(card => card.Build)))
        {
            _cards = [.. builds.Select(Card)];
            if (builds.Length == 0)
            {
                _cards.Add(new BuildCard("", "Add your first build", "Pick your Fortnite folder", "plain"));
            }
            else if (builds.Length == 1)
            {
                _cards.Add(new BuildCard("", "Add a build", "Any supported version", "plain"));
            }

            Cards = [.. _cards.Take(Room)];
        }

        var now = _time.GetLocalNow();
        foreach (var card in _cards.Where(card => !card.Adds))
        {
            card.Chosen = card.Build == _model.SelectedBuild?.Name;
            card.Played = card.Chosen && _model.GameLoading ? "Loading…" : card.Chosen && _model.AnyClientRunning ? "Playing now" : played.TryGetValue(card.Build, out var last) ? When(last, now) : "";
        }
    }

    /// <summary>Only ever the player name of the account button: no other name on this PC is anybody's business.</summary>
    internal static string Greet(string player, bool newHere)
    {
        var hello = newHere ? "Welcome to Core" : "Welcome back";
        return player.Trim() is { Length: > 0 } name ? $"{hello}, {name}" : hello;
    }

    /// <summary>The first of these that is true.</summary>
    internal static string Say(HelloFacts facts)
    {
        if (!facts.HasBuild)
        {
            return "Add your Fortnite folder and you're ready to go.";
        }

        if (facts.Loading)
        {
            return GameWindows.LoadingText;
        }

        if (facts.Playing)
        {
            return "Have a good match.";
        }

        if (facts.NeedsFix)
        {
            return "One thing to put right first: see the panel on the right.";
        }

        if (facts.LastGame is { } game && Result(game) is { } result)
        {
            return result;
        }

        if (facts.StreakDays >= 2)
        {
            return facts.PlayedToday ? $"You've played {facts.StreakDays} days in a row." : $"{facts.StreakDays} days in a row. Play today to keep it going.";
        }

        return facts.ServersReady switch
        {
            0 => "Pick a build and press Play.",
            1 => "Your server is ready.",
            { } servers => $"Your {servers} servers are ready.",
        };
    }

    private static string? Result(PlayerStats game)
    {
        static string Count(long number, string one) => number == 1 ? $"1 {one}" : $"{number} {one}s";
        return game switch
        {
            { Matches: <= 0 } => null,
            { Matches: 1, Wins: > 0, Eliminations: > 0 } => $"You won your last match, with {Count(game.Eliminations, "elimination")}.",
            { Matches: 1, Wins: > 0 } => "You won your last match.",
            { Matches: 1, Eliminations: > 0 } => $"{Count(game.Eliminations, "elimination")} in your last match.",
            { Matches: 1 } => null,
            _ => $"Last time: {game.Matches} matches, {Count(game.Wins, "win")}, {Count(game.Eliminations, "elimination")}.",
        };
    }

    /// <summary>The builds played last, then the one chosen at the start, then as they were added. A click changes none of it.</summary>
    internal static IEnumerable<BuildSettings> Order(IReadOnlyList<BuildSettings> builds, IReadOnlyDictionary<string, DateTimeOffset> played, string? first) =>
        builds.OrderByDescending(build => played.TryGetValue(build.Name, out var last) ? last : DateTimeOffset.MinValue).ThenByDescending(build => build.Name == first);

    internal static string When(DateTimeOffset last, DateTimeOffset now) => (DateOnly.FromDateTime(now.DateTime).DayNumber - DateOnly.FromDateTime(last.ToOffset(now.Offset).DateTime).DayNumber) switch
    {
        <= 0 => "Played today",
        1 => "Played yesterday",
        < 14 and var days => $"Played {days} days ago",
        _ => "Played " + last.ToOffset(now.Offset).ToString(last.Year == now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture),
    };

    private static BuildCard Card(BuildSettings build)
    {
        var version = KnownBuilds.VersionOf(build.Changelist);
        var look = Wardrobe.SeasonLook(Version.TryParse(version, out var parsed) ? parsed : null);
        return version is null ? new(build.Name, build.Name, "", look)
            : new(build.Name, PresenceText.Season(version) ?? (KnownBuilds.HasBattleRoyale(build.Changelist) ? "Pre-season" : "Save the World"), version, look);
    }

    private void OnGameStarted()
    {
        _before = (_model.Stats.Stats, _model.PlayerName, _model.UsingRemote);
        _lastGame = null;
        if (_model.SelectedBuild?.Name is { } name)
        {
            _parts.Look.Change(look =>
            {
                look.LastPlayed[name] = _time.GetLocalNow();
                foreach (var gone in look.LastPlayed.Keys.Except(_model.Builds.Select(build => build.Name)).ToArray())
                {
                    look.LastPlayed.Remove(gone);
                }
            });
        }
    }

    private async Task OnGameEndedAsync()
    {
        var (before, player, remote) = _before;
        await _model.Stats.RefreshAsync(again: true);
        // Another player or backend: those numbers don't belong together.
        if (before is not null && _model.Stats.Stats is { } after && player == _model.PlayerName && remote == _model.UsingRemote)
        {
            _lastGame = new(after.Wins - before.Wins, after.Eliminations - before.Eliminations, after.Matches - before.Matches);
        }

        Soon();
    }

    /// <summary>Several changes come together: one look at them, once they are all there.</summary>
    private void Soon()
    {
        if (!_due)
        {
            _due = true;
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.DataBind, Refresh);
        }
    }
}
