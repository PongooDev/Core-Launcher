using System.Text.RegularExpressions;

namespace Core.Launcher;

/// <summary>What a button under an answer can do besides opening a page; the parts of the launcher fill in what they can.</summary>
public interface IHelpDoors
{
    void Open(LauncherPage page);

    void OpenSettings(int tab);

    /// <param name="page">The panel's own address part, "#/players".</param>
    void OpenPanel(string page);

    /// <summary>The player's numbers in a sentence, or why there are none.</summary>
    Task<string> StatsAsync();

    /// <summary>The names of answers.json's "doing" that work now; a button for the others is left out.</summary>
    bool Can(string what);

    Task DoAsync(string what);
}

/// <summary>
/// Corey's answers from answers.json. He looks at the launcher's real state before he speaks, remembers the last topic and
/// what he said, and changes nothing himself: that takes a click on a button that says what it does.
/// Buttons ("do"): go:Page, settings:tab, panel:#/page, ask:id or ask:id=Label, change:setting, fix, or a name of "doing".
/// </summary>
public sealed partial class CoreyHelp : IHelp
{
    private const int MaxSuggestions = 4;

    private readonly HelpData _data;
    /// <summary>Made for the first question, not while the launcher starts.</summary>
    private readonly Lazy<HelpMatcher> _matcher;
    private readonly ILauncherState _state;
    private readonly IAdminActions _admin;
    private readonly IHelpDoors _doors;
    private readonly Dictionary<string, HelpEntry> _entries;
    private readonly Dictionary<string, int> _said = [];
    private readonly Random _random;
    private readonly HashSet<string> _asked = [];
    private readonly HelpQuiz _quiz;
    private HelpEntry? _topic;

    public CoreyHelp(ILauncherState state, IAdminActions admin, IHelpDoors doors, HelpData? data = null, Random? random = null)
    {
        (_state, _admin, _doors) = (state, admin, doors);
        _data = data ?? HelpData.Load();
        _random = random ?? new Random();
        _entries = _data.Answers.ToDictionary(entry => entry.Id);
        _matcher = new Lazy<HelpMatcher>(() => Matcher(_data));
        _quiz = new HelpQuiz(_data.Quiz, _random, Pick);
    }

    internal static HelpMatcher Matcher(HelpData data) =>
        new(data, data.Answers.Where(entry => entry.Whole is null || entry.Also is not null).SelectMany(entry => (entry.Also ?? []).Prepend(entry.Ask).Select(phrase => (entry.Id, phrase)))
            .Concat(data.Events.SelectMany(live => live.Words.SelectMany(word => new[] { word, $"start {word}", $"start {word} event" }).Select(phrase => (EventId(live), phrase))))
            .Concat(data.Commands.SelectMany(command => command.Words.Prepend("cheat " + command.Name).Select(phrase => (CommandId(command), phrase)))));

    public IReadOnlyList<string> Suggestions =>
        [.. _data.Answers.Where(entry => entry.Chip > 0 && !_asked.Contains(entry.Id) && (entry.ChipIf is null || Holds(entry.ChipIf)) && BuildRange.Holds(entry.Builds, _state.BuildVersion))
            .OrderByDescending(entry => entry.ChipIf is null ? entry.Chip : entry.Chip + 10).Take(MaxSuggestions).Select(entry => entry.Ask)];

    public event Action<string>? Opened;

    public void Open(string question = "") => Opened?.Invoke(question);

    public async Task<HelpAnswer> AskAsync(string question, CancellationToken cancel)
    {
        if (_quiz.Typed(question) is { } played)
        {
            return played;
        }

        var hits = _matcher.Value.Find(question);
        // Every word of a question of his own is a sure hit, also when it is made of small words.
        if (_data.Answers.FirstOrDefault(entry => string.Equals(entry.Ask, question.Trim(), StringComparison.OrdinalIgnoreCase)) is { } picked)
        {
            hits = [(picked.Id, 1)];
        }
        else if (_matcher.Value.Whole(question) is { } whole)
        {
            hits = [(whole, 1)];
        }

        if (hits.Count == 0 || hits[0].Score < HelpMatcher.Maybe)
        {
            return new HelpAnswer(Pick("unknown", _data.Unknown), Buttons(["discord", "logs"], question), Known: false);
        }

        if (hits[0].Score < HelpMatcher.Sure)
        {
            var close = hits.Where(hit => hit.Score > hits[0].Score * 0.75).Take(3).ToList();
            var asks = close.Where(hit => _entries.GetValueOrDefault(hit.Id) is not { Chat: true }).Select(hit => "ask:" + hit.Id).ToArray();
            return asks.Length == 0
                ? new HelpAnswer(Pick("unknown", _data.Unknown), Buttons(["discord", "logs"], question), Known: false)
                : new HelpAnswer(Pick("unsure", _data.Unsure), Buttons([.. asks, "discord"], question));
        }

        return await AnswerAsync(hits[0].Id, question, cancel);
    }

    private async Task<HelpAnswer> AnswerAsync(string id, string question, CancellationToken cancel)
    {
        if (_data.Events.FirstOrDefault(live => EventId(live) == id) is { } live)
        {
            return await EventAsync(live, question, cancel);
        }

        if (_data.Commands.FirstOrDefault(command => CommandId(command) == id) is { } command)
        {
            return Command(command, question);
        }

        var entry = _entries[id];
        _asked.Add(id);
        switch (entry.Special)
        {
            case "quiz":
                return _quiz.Next();
            case "quizscore":
                return _quiz.Standing();
            case "quizstop":
                return _quiz.Stop();
            case "event":
                return await EventsAsync(question, cancel);
            case "trouble":
                _topic = entry;
                return Trouble(question, past: entry.Id == "serverfail");
            case "stats":
                return new HelpAnswer(await _doors.StatsAsync(), []);
            case "no":
                return StillBroken(entry, question);
        }

        if (!entry.Chat)
        {
            _topic = entry;
        }

        if (entry.Builds is { } builds && !BuildRange.Holds(builds, _state.BuildVersion))
        {
            return new HelpAnswer(Fill(_data.WrongBuild).Replace("{range}", BuildRange.Text(builds)), []);
        }

        var when = entry.When?.FirstOrDefault(when => Holds(when.If));
        var text = Pick(entry.Id + when?.If, when?.Say ?? entry.Say ?? []);
        var (now, changes) = await ChangesAsync(when is null || entry.Host ? entry.Do : when.Do, question, cancel);
        if (entry.Host)
        {
            text = !_state.OwnBackend ? $"{_data.FriendsPanel} {text}" : text + now;
            if (_state is { OwnBackend: true, CanOpenAdminPanel: false })
            {
                text += " " + _data.NotRunning;
            }
        }

        return new HelpAnswer(Fill(text), [.. changes, .. Buttons(when?.Do ?? entry.Do, question)], Check: !entry.Chat && entry.Id != "tour");
    }

    /// <summary>"That didn't help": the topic's second try, then the check for known problems, then people.</summary>
    private HelpAnswer StillBroken(HelpEntry no, string question)
    {
        var topic = _topic;
        _topic = null;
        return topic switch
        {
            { More: { } more } => new HelpAnswer(Fill(more), [.. Buttons([.. topic.Do ?? [], "discord"], question).Take(4)]),
            { Special: "trouble" } or null => new HelpAnswer(Pick(no.Id, no.Say!), Buttons(no.Do, question)),
            _ => Trouble(question),
        };
    }

    /// <summary>
    /// What is wrong right now: Home's own status, its last message, then the launcher log's failures that nothing later
    /// ended. What keeps nobody from playing is only mentioned after "all fine".
    /// </summary>
    private HelpAnswer Trouble(string question, bool past = false)
    {
        if (_state.NeedsFix && !_state.Status.StartsWith("Ready", StringComparison.Ordinal))
        {
            return Shown(_state.Status) is { } blocking ? Known(blocking)
                : new HelpAnswer(Fill("Home says: {status}."), Buttons(["fix", "logs", "discord"], question), Check: true);
        }

        if (_state.Error.Length > 0)
        {
            return Shown(_state.Error) is { } said ? Known(said)
                : new HelpAnswer(Fill($"The launcher says: {_state.Error}"), Buttons(["logs", "discord"], question), Check: true);
        }

        var logged = Logged(_state.LauncherLog);
        var updates = Shown(_state.UpdateProblem);
        if ((Shown(_state.Status) ?? logged.FirstOrDefault(hit => !hit.Over && !hit.Trouble.Minor).Trouble ?? (updates is { Minor: false } ? updates : null)) is { } now)
        {
            return Known(now);
        }

        if (_state.HostingRefusal.Length > 0)
        {
            return new HelpAnswer(Fill($"The servers can't run there: {_state.HostingRefusal}."), Buttons(["go:Servers", "discord"], question), Check: true);
        }

        if (_state.ServerFailed)
        {
            return new HelpAnswer(_data.ServerDown, Buttons(["go:Servers", "logs", "discord"], question), Check: true);
        }

        if (past && logged.FirstOrDefault(hit => hit is { Over: true, Trouble.Was: not null }).Trouble is { } earlier)
        {
            return new HelpAnswer(earlier.Was!, Buttons(["report", "discord"], question));
        }

        var minor = updates ?? logged.FirstOrDefault(hit => !hit.Over).Trouble;
        return new HelpAnswer(Fill(Pick("fine", _data.Fine)) + (minor is null ? "" : $" {_data.SmallTrouble}{minor.Say}"), Buttons([.. minor?.Do ?? [], "go:Logs", "logs", "discord"], question));

        HelpAnswer Known(HelpTrouble trouble) => new(trouble.Say, Buttons([.. trouble.Do ?? [], "discord"], question), Check: true);
    }

    private HelpTrouble? Shown(string message) =>
        message.Length == 0 ? null : _data.Troubles.FirstOrDefault(trouble => trouble.Shown is { } shown && Regex.IsMatch(message, shown, RegexOptions.IgnoreCase));

    /// <summary>The troubles whose own line is in the launcher's log, the newest first, and whether a later line ended them.</summary>
    private List<(HelpTrouble Trouble, bool Over)> Logged(IReadOnlyList<string> log)
    {
        var lines = log.Select(line => Time().Replace(line, "")).ToList();
        var found = new List<(HelpTrouble Trouble, bool Over, int At)>();
        foreach (var trouble in _data.Troubles.Where(trouble => trouble.Find is not null))
        {
            for (var at = 0; at < lines.Count; ++at)
            {
                if (Regex.Match(lines[at], trouble.Find!) is { Success: true } match)
                {
                    var gone = trouble.Gone?.Replace("{n}", Regex.Escape(match.Groups[1].Value));
                    found.Add((trouble, gone is not null && lines.Skip(at + 1).Any(line => Regex.IsMatch(line, gone)), at));
                }
            }
        }

        return [.. found.OrderByDescending(hit => hit.At).Select(hit => (hit.Trouble, hit.Over))];
    }

    private Task<HelpAnswer> EventsAsync(string question, CancellationToken cancel)
    {
        _topic = _entries["events"];
        var here = _data.Events.Where(live => _state.BuildVersion is not null && BuildRange.Holds(live.Builds, _state.BuildVersion)).ToList();
        if (here.Count == 1)
        {
            return EventAsync(here[0], question, cancel);
        }

        var names = (here.Count > 0 ? here : [.. _data.Events]).Select(live => $"{live.Name} ({BuildRange.Text(live.Builds)})");
        return Task.FromResult(new HelpAnswer(Fill(here.Count > 0 || _state.BuildVersion is null ? _data.EventAnswers.Several : _data.EventAnswers.None).Replace("{list}", string.Join(", ", names)), [], Check: false));
    }

    private async Task<HelpAnswer> EventAsync(HelpEvent live, string question, CancellationToken cancel)
    {
        _topic = _entries["events"];
        if (!BuildRange.Holds(live.Builds, _state.BuildVersion))
        {
            return new HelpAnswer(Fill($"{live.Name} is on {BuildRange.Text(live.Builds)}, and you've picked {{build}}. Change the build on Home first."), Buttons(["go:Home"], question));
        }

        var steps = live.Say ?? $"{(live.How ?? _data.EventAnswers.How).Replace("{event}", live.Panel)} {live.Game}";
        if (!_state.OwnBackend)
        {
            return new HelpAnswer($"{_data.FriendsPanel} {steps}", [], Check: true);
        }

        var (now, changes) = live.Change ? await ChangesAsync([$"change:event.{live.Id}"], question, cancel) : ("", []);
        return new HelpAnswer(steps + now + (_state.CanOpenAdminPanel ? "" : " " + _data.NotRunning), [.. changes, .. Buttons(["panel:#/events"], question)], Check: true);
    }

    /// <summary>The buttons that change a panel setting themselves, and what it is set to now.</summary>
    private async Task<(string Now, IReadOnlyList<HelpAction> Buttons)> ChangesAsync(string[]? wanted, string question, CancellationToken cancel)
    {
        var settings = (wanted ?? []).Where(name => name.StartsWith("change:", StringComparison.Ordinal)).Select(name => name[7..]).ToList();
        if (settings.Count == 0 || !_state.OwnBackend || !_state.CanOpenAdminPanel)
        {
            return ("", []);
        }

        var offers = await _admin.OffersAsync(settings, question, cancel);
        var now = string.Join(" ", offers.Select(offer => offer.Now).Where(text => text.Length > 0).Distinct());
        return (now.Length > 0 ? $" Right now: {now}" : "", [.. offers.Select(offer => new HelpAction(offer.Label, () => Task.CompletedTask, async () =>
        {
            var result = await _admin.DoAsync(offer, CancellationToken.None);
            return new HelpAnswer(result.Now, result.Undo is { } undo ? [undo] : []);
        }))]);
    }

    private IReadOnlyList<HelpAction> Buttons(string[]? wanted, string question)
    {
        var buttons = new List<HelpAction>();
        foreach (var name in wanted ?? [])
        {
            var (kind, rest) = name.Split(':', 2) is [var left, var right] ? (left, right) : (name, "");
            var button = kind switch
            {
                "go" => Go(Enum.Parse<LauncherPage>(rest)),
                "settings" => new HelpAction("Open Settings", Now(() => _doors.OpenSettings(int.Parse(rest)))),
                "panel" when _state is { OwnBackend: true, CanOpenAdminPanel: true } =>
                    new HelpAction(rest == "#/dashboard" ? "Open admin panel" : $"Admin panel: {char.ToUpperInvariant(rest[2])}{rest[3..]}", Now(() => _doors.OpenPanel(rest))),
                "ask" => rest.Split('=') is [var id, var label] ? Ask(id, label) : Ask(rest),
                "fix" when _state is { NeedsFix: true, FixLabel.Length: > 0 } => new HelpAction(_state.FixLabel, _state.FixAsync),
                _ when _data.Doing.TryGetValue(kind, out var label) && _doors.Can(kind) => new HelpAction(label, () => _doors.DoAsync(kind)),
                _ => null,
            };
            if (button is not null && buttons.All(other => other.Label != button.Label))
            {
                buttons.Add(button);
            }
        }

        return buttons;

        HelpAction Go(LauncherPage page) => new(page == LauncherPage.Profile ? "Open Move profile" : $"Open {page}", Now(() => _doors.Open(page)));

        HelpAction? Ask(string id, string? label = null) => _entries.GetValueOrDefault(id) is { } entry ? new HelpAction(label ?? entry.Ask, () => Task.CompletedTask, () => AnswerAsync(id, entry.Ask, CancellationToken.None))
            : _data.Events.FirstOrDefault(live => EventId(live) == id) is { } live ? new HelpAction(live.Name, () => Task.CompletedTask, () => AnswerAsync(id, live.Name, CancellationToken.None))
            : null;

        static Func<Task> Now(Action action) => () =>
        {
            action();
            return Task.CompletedTask;
        };
    }

    private HelpAnswer Command(HelpCommand command, string question)
    {
        _topic = _entries["cheats"];
        if (!BuildRange.Holds(command.Builds, _state.BuildVersion))
        {
            return new HelpAnswer(Fill(_data.WrongBuild).Replace("{range}", BuildRange.Text(command.Builds!)), []);
        }

        var answers = _data.CommandAnswers;
        string?[] parts = [answers.How.Replace("{type}", command.Type).Replace("{say}", command.Say),
            command.Mode switch { "br" => answers.Br, "stw" => answers.Stw, _ => null }, _state.OwnBackend ? null : answers.Friend];
        return new HelpAnswer(string.Join(' ', parts.Where(part => part is not null)), Buttons(["ask:cheats"], question), Check: true);
    }

    private static string CommandId(HelpCommand command) => "cheat." + command.Name;

    private static string EventId(HelpEvent live) => "event." + live.Id;

    /// <summary>Another wording than the last time, when there is one.</summary>
    private string Pick(string key, string[] texts)
    {
        if (texts.Length < 2)
        {
            return texts.FirstOrDefault() ?? "";
        }

        var at = _said.TryGetValue(key, out var last) ? (last + 1 + _random.Next(texts.Length - 1)) % texts.Length : _random.Next(texts.Length);
        _said[key] = at;
        return texts[at];
    }

    /// <summary>Every word must hold: "own stopped", "build&lt;11.0".</summary>
    private bool Holds(string condition) => condition.Split(' ').All(word => word switch
    {
        "own" => _state.OwnBackend,
        "friend" => !_state.OwnBackend,
        "running" => _state.BackendRunning,
        "stopped" => !_state.BackendRunning,
        "hosting" => _state.Hosting,
        "nothosting" => !_state.Hosting,
        "loading" => _state.GameLoading,
        "ingame" => _state.GameRunning,
        "nobuild" => _state.Build is null,
        "fix" => _state.NeedsFix && !_state.Status.StartsWith("Ready", StringComparison.Ordinal),
        "error" => _state.Error.Length > 0,
        "update" => _state.UpdateAvailable,
        "failed" => _state.ServerFailed,
        "played" => _state.JustPlayed,
        "updated" => _state.JustUpdated,
        "nostreak" => _state.StreakDays == 0,
        _ when word.StartsWith("build>=", StringComparison.Ordinal) => _state.BuildVersion is { } build && build >= Version.Parse(word[7..]),
        _ when word.StartsWith("build<", StringComparison.Ordinal) => _state.BuildVersion is { } build && build < Version.Parse(word[6..]),
        _ => throw new FormatException($"answers.json: unknown condition {word}"),
    });

    private string Fill(string text)
    {
        var name = _state.PlayerName.Split('@')[0].Trim();
        text = text.Replace("{name}", name.Length > 0 ? name : "you").Replace("{build}", _state.Build is { } build ? build.Replace("Fortnite ", "") : "your build")
            .Replace("{backend}", End(_state.BackendSummary)).Replace("{servers}", End(_state.ServersSummary)).Replace("{support}", End(_state.Support))
            .Replace("{status}", End(_state.Status)).Replace("{streak}", _state.StreakDays == 1 ? "1 day" : $"{_state.StreakDays} days in a row");
        return Private(text);

        static string End(string part) => part.Trim().TrimEnd('.', '…');
    }

    /// <summary>A status or an error can name a friend's address or a folder of this PC; he doesn't repeat them.</summary>
    internal static string Private(string text) => Folder().Replace(Address().Replace(text, "that address"), "that folder");

    [GeneratedRegex(@"^\[[\d:.]+\] ")]
    private static partial Regex Time();

    [GeneratedRegex(@"(?:https?://)?(?:\d{1,3}(?:\.\d{1,3}){3}|\[[0-9a-f:]+\]|(?<=://)[\w.-]+)(?::\d+)?(?:/\S*)?", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    [GeneratedRegex(@"\b[A-Z]:\\[^:*?""<>|\r\n]*(?=[ .,;:)]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Folder();
}
