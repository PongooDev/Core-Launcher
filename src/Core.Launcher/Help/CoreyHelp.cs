using System.Text.RegularExpressions;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Builds;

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

    /// <summary>Report a bug, with what the player said of it filled in.</summary>
    void Report(string words, ReportAbout about);
}

/// <summary>
/// Corey's answers from answers.json. He looks at the launcher's real state before he speaks, remembers the last topic and
/// what he said, and changes nothing himself: that takes a click on a button that says what it does.
/// Buttons ("do"): go:Page, settings:tab, panel:#/page, ask:id or ask:id=Label, change:setting, fix, or a name of "doing".
/// </summary>
public sealed partial class CoreyHelp : IHelp
{
    private const int MaxSuggestions = 4;
    private const int MostButtons = 6;
    /// <summary>How well an answer has to fit to be given although another one comes close (<see cref="IsSure"/>).</summary>
    private const double Clear = 0.9;
    private const double Likely = 0.72;
    /// <summary>From here on an answer may be meant, so he asks back before he takes it for a bug nobody knows.</summary>
    private const double Close = 0.55;

    private readonly HelpData _data;
    /// <summary>Made for the first question, not while the launcher starts.</summary>
    private readonly Lazy<HelpMatcher> _matcher;
    private readonly ILauncherState _state;
    private readonly IAdminActions _admin;
    private readonly IHelpDoors _doors;
    private readonly Dictionary<string, HelpEntry> _entries;
    private readonly Dictionary<string, int> _said = [];
    private readonly Random _random;
    private readonly HashSet<string> _seen = [];
    private readonly HelpQuiz _quiz;
    private HelpEntry? _topic;
    /// <summary>How many of the topic's next steps he has given already.</summary>
    private int _steps;
    /// <summary>The build a question named, for its answer only.</summary>
    private Version? _asked;
    /// <summary>What a yes would do: the change he just asked about, and only until the next thing said.</summary>
    private Func<Task<HelpAnswer>>? _waiting;

    private readonly BugTalk _bugs;
    /// <summary>The bug the player just told of: a report has these words in it. Gone with the next thing said that isn't about it.</summary>
    private (string Words, ReportAbout About)? _told;

    /// <summary>The ids his last answer was made of, and the ones he asked back about, for the tests.</summary>
    internal List<string> Answered { get; } = [];
    internal List<string> AskedBack { get; } = [];

    public CoreyHelp(ILauncherState state, IAdminActions admin, IHelpDoors doors, HelpData? data = null, Random? random = null)
    {
        (_state, _admin, _doors) = (state, admin, doors);
        _data = data ?? HelpData.Shared;
        _random = random ?? new Random();
        _entries = _data.Answers.ToDictionary(entry => entry.Id);
        _matcher = new Lazy<HelpMatcher>(() => Matcher(_data));
        _bugs = new BugTalk(_data.Bug);
        _quiz = new HelpQuiz(_data.Quiz, _random, Pick);
    }

    internal static HelpMatcher Matcher(HelpData data) =>
        new(data, data.Answers.Where(entry => entry.Whole is null || entry.Also is not null).SelectMany(entry => (entry.Also ?? []).Prepend(entry.Ask).Select(phrase => (entry.Id, phrase)))
            .Concat(data.Events.SelectMany(live => live.Words.SelectMany(word => new[] { word, $"start {word}", $"start {word} event" }).Select(phrase => (EventId(live), phrase))))
            .Concat(data.Commands.SelectMany(command => command.Words.Prepend("cheat " + command.Name).Select(phrase => (CommandId(command), phrase)))));

    public IReadOnlyList<string> Suggestions =>
        [.. _data.Answers.Where(entry => entry.Chip > 0 && !_seen.Contains(entry.Id) && (entry.ChipIf is null || Holds(entry.ChipIf)) && BuildRange.Holds(entry.Builds, _state.BuildVersion))
            .OrderByDescending(entry => entry.ChipIf is null ? entry.Chip : entry.Chip + 10).Take(MaxSuggestions).Select(entry => entry.Ask)];

    public event Action<string>? Opened;

    public void Open(string question = "") => Opened?.Invoke(question);

    public async Task<HelpAnswer> AskAsync(string question, CancellationToken cancel)
    {
        Answered.Clear();
        AskedBack.Clear();
        _asked = null;
        var waiting = _waiting;
        _waiting = null;
        _told = _bugs.About(question) is { } about ? (question.Trim(), about) : Failed().IsMatch(question) || HostOrder.IsYes(question) ? _told : null;
        if (waiting is not null && HostOrder.IsYes(question))
        {
            return await waiting();
        }

        if (waiting is not null && HostOrder.IsNo(question))
        {
            return LeftAlone;
        }

        if (_quiz.Typed(question) is { } played)
        {
            return played;
        }

        // Every word of a question of his own is a sure hit, also when it is made of small words.
        if (_data.Answers.FirstOrDefault(entry => string.Equals(entry.Ask, question.Trim(), StringComparison.OrdinalIgnoreCase)) is { } picked)
        {
            return await AnswerAsync(picked.Id, question, cancel);
        }

        return await AboutTheTopicAsync(question, cancel) ?? await OrderAsync(question, cancel) ?? await AboutABuildAsync(question, cancel) ?? await SeveralAsync(question, cancel)
            ?? await AnswerAsync(Hits(FollowUp().Replace(question, "") is { Length: > 0 } rest ? rest : question), question, cancel);
    }

    /// <summary>The best answer, the closest ones to pick from, or none.</summary>
    private async Task<HelpAnswer> AnswerAsync(IReadOnlyList<(string Id, double Score)> hits, string question, CancellationToken cancel)
    {
        if (IsSure(hits))
        {
            return await AnswerAsync(hits[0].Id, question, cancel);
        }

        if (_told is { } told && told.Words == question.Trim() && (hits.Count == 0 || hits[0].Score < Close))
        {
            return Bug();
        }

        var close = hits.Count > 0 && hits[0].Score >= HelpMatcher.Maybe ? Asks(hits.Where(hit => hit.Score > hits[0].Score * 0.75)) : [];
        if (close.Length > 0)
        {
            return new HelpAnswer(Pick("unsure", _data.Unsure), Buttons([.. close], question));
        }

        var near = Asks(_matcher.Value.Near(question));
        return new HelpAnswer(Pick("unknown", _data.Unknown) + (near.Length > 0 ? " " + _data.Nearest : ""), Buttons([.. near, "ask:topics", "report"], question), Known: false);

        string[] Asks(IEnumerable<(string Id, double Score)> ids)
        {
            string[] asks = [.. ids.Where(hit => _entries.GetValueOrDefault(hit.Id) is not { Chat: true } && !hit.Id.StartsWith("cheat.", StringComparison.Ordinal)).Take(3).Select(hit => hit.Id)];
            AskedBack.AddRange(asks);
            return [.. asks.Select(id => "ask:" + id)];
        }
    }

    /// <summary>A bug nobody has an answer for: what may help first, and only then the report.</summary>
    private HelpAnswer Bug()
    {
        Answered.Add("bug");
        if (Build is { } build && KnownBuilds.SupportOf(build) == BuildSupport.Unsupported)
        {
            return new HelpAnswer(Fill(_data.BugBuild), Buttons(["go:Home"], ""));
        }

        if (_state.UpdateAvailable)
        {
            return new HelpAnswer(_data.BugUpdate, Buttons(["update"], ""));
        }

        _waiting = () =>
        {
            Report();
            return Task.FromResult(new HelpAnswer(_data.BugSent, []));
        };
        return new HelpAnswer(_data.BugSay, Buttons(["report"], ""));
    }

    private void Report()
    {
        if (_told is { } told)
        {
            _doors.Report(told.Words, told.About);
        }
    }

    /// <summary>"Still nothing" and "where is that?" name nothing themselves: they are about what he just explained.</summary>
    private async Task<HelpAnswer?> AboutTheTopicAsync(string question, CancellationToken cancel)
    {
        if (_topic is not { } topic || _matcher.Value.Whole(question) is { } whole && _entries[whole].Special != "no")
        {
            return null;
        }

        // After "does 9.40 work" the "where do I get it" is about the build itself.
        if (Pointing().IsMatch(question) && !(topic.Id == "versions" && question.Contains("get", StringComparison.OrdinalIgnoreCase)))
        {
            var steps = _steps;
            var again = await AnswerAsync(topic.Id, question, cancel);
            _steps = steps;
            return again with { Text = "Once more: " + again.Text };
        }

        if (!Failed().IsMatch(question))
        {
            return null;
        }

        // Something else he knows for sure is a new question, and so is a longer one that brings words of its own.
        var hits = Hits(question);
        var same = IsSure(hits) && (hits[0].Id == topic.Id || _entries.GetValueOrDefault(hits[0].Id) is { Special: "no" or "trouble" });
        if (IsSure(hits) && !same || !same && !Still().IsMatch(question) && !_matcher.Value.IsBare(question) && question.Count(letter => letter == ' ') > 2)
        {
            return null;
        }

        Answered.Add("no");
        return StillBroken(_entries["no"], question);
    }

    /// <summary>The weaker the best one is, the further behind the next one has to be.</summary>
    private static bool IsSure(IReadOnlyList<(string Id, double Score)> hits)
    {
        if (hits.Count == 0 || hits[0].Score < HelpMatcher.Sure)
        {
            return false;
        }

        var lead = hits.Count > 1 && !Related(hits[0].Id, hits[1].Id) ? hits[0].Score - hits[1].Score : 1;
        return lead >= (hits[0].Score switch { >= Clear => 0, >= Likely => 0.07, _ => 0.15 });
    }

    /// <summary>One event and the events' page, or a season and another, are no two meanings to choose from.</summary>
    private static bool Related(string one, string other) => one.Split('.')[0].TrimEnd('s') == other.Split('.')[0].TrimEnd('s');

    private IReadOnlyList<(string Id, double Score)> Hits(string question) => _matcher.Value.Whole(question) is { } whole ? [(whole, 1)]
        // Small talk is only what is said as such: "where did it go" is no goodbye.
        : [.. _matcher.Value.Find(question).Where(hit => hit.Score > 0.9 || question.Count(letter => letter == ' ') < 3 || _entries.GetValueOrDefault(hit.Id) is not { Chat: true })];

    /// <summary>
    /// A build in the question counts for this answer in place of the picked one. "And on 15.20?" is the last topic again;
    /// with nothing but a build it is about whether that one works.
    /// </summary>
    private async Task<HelpAnswer?> AboutABuildAsync(string question, CancellationToken cancel)
    {
        var builds = HelpMatcher.Builds(question);
        _asked = builds.Count == 1 ? builds[0] : null;
        if (builds.Count == 0 || !_matcher.Value.IsBare(question))
        {
            return null;
        }

        return await AnswerAsync(builds.Count == 1 ? (FollowUp().IsMatch(question) || OnBuild().IsMatch(question)) && _topic is { } topic ? topic.Id : "versions" : "samebuild", question, cancel);
    }

    /// <summary>"How do I add bots and how do I make them harder": each on its own, when both are sure.</summary>
    private async Task<HelpAnswer?> SeveralAsync(string question, CancellationToken cancel)
    {
        var parts = Between().Split(question).Where(part => part.Trim().Length > 0 && !_matcher.Value.IsBare(part)).ToList();
        if (parts.Count is not (2 or 3))
        {
            return null;
        }

        var ids = parts.Select(Hits).Where(hits => IsSure(hits) && _entries.GetValueOrDefault(hits[0].Id) is not { Chat: true }).Select(hits => hits[0].Id).ToList();
        if (ids.Count != parts.Count || ids.Distinct().Count() != ids.Count)
        {
            return null;
        }

        var answers = new List<HelpAnswer>();
        foreach (var (id, part) in ids.Zip(parts))
        {
            answers.Add(await AnswerAsync(id, part, cancel));
        }

        // A yes would be for only one of them.
        _waiting = null;
        return new HelpAnswer(string.Join("\n\n", answers.Select(answer => answer.Text)), [.. answers.SelectMany(answer => answer.Actions).DistinctBy(action => action.Label).Take(MostButtons)], Check: answers.Any(answer => answer.Check));
    }

    private static HelpAnswer LeftAlone => new("Fine, it stays as it is.", []);

    /// <summary>Something to do in the panel: he says what it would change, and only a yes or the button does it.</summary>
    private async Task<HelpAnswer?> OrderAsync(string question, CancellationToken cancel)
    {
        if (HostOrder.HandsOff(question))
        {
            // His own account from the start again: that has its own answer, and he still doesn't do it.
            if (Hits(question) is { Count: > 0 } own && own[0].Id == "resetaccount" && IsSure(own))
            {
                return null;
            }

            return new HelpAnswer(_state.OwnBackend ? $"Taking things away for good is yours to do, not mine. It's in the panel, under Players.{(_state.CanOpenAdminPanel ? "" : " " + _data.NotRunning)}" : _data.HostOnly, Buttons(["panel:#/players"], question));
        }

        if (HostOrder.Parse(question) is not { } order)
        {
            return null;
        }

        // A name could be anything, so the big live events keep their own answer and a friend's panel isn't mentioned.
        var maybe = order.Kind is HostOrderKind.Named or HostOrderKind.Item;
        if (order.Kind == HostOrderKind.Named && Hits(question) is { Count: > 0 } hits && hits[0].Score >= HelpMatcher.Sure && hits[0].Id.StartsWith("event", StringComparison.Ordinal))
        {
            return null;
        }

        if (!_state.OwnBackend || !_state.CanOpenAdminPanel)
        {
            return maybe ? null : new HelpAnswer(_state.OwnBackend ? _data.NotRunning : _data.HostOnly, []);
        }

        return await _admin.OrderAsync(question, cancel) is { } found ? Ordered(found) : null;
    }

    private HelpAnswer Ordered(AdminOrder order)
    {
        Answered.Add("order");
        var buttons = new List<HelpAction>();
        _waiting = null;
        if (order.Change is { } change)
        {
            _waiting = () => ChangeAsync(change);
            buttons.Add(new HelpAction(change.Label, () => Task.CompletedTask, _waiting));
            buttons.Add(new HelpAction("Leave it", () => Task.CompletedTask, () =>
            {
                _waiting = null;
                return Task.FromResult(LeftAlone);
            }));
        }

        buttons.AddRange((order.Choices ?? []).Select(choice => new HelpAction(choice.Label, () => Task.CompletedTask, async () => Ordered(await choice.PickAsync(CancellationToken.None)))));
        return new HelpAnswer(order.Text, [.. buttons, .. order.Page is { } page ? Buttons([$"panel:{page}"], "") : []]);
    }

    private async Task<HelpAnswer> ChangeAsync(AdminChange change)
    {
        _waiting = null;
        var result = await change.DoAsync(CancellationToken.None);
        return new HelpAnswer(result.Now, result.Undo is { } undo ? [undo] : []);
    }

    private async Task<HelpAnswer> AnswerAsync(string id, string question, CancellationToken cancel)
    {
        Answered.Add(id);
        if (_data.Events.FirstOrDefault(live => EventId(live) == id) is { } live)
        {
            return await EventAsync(live, question, cancel);
        }

        if (_data.Commands.FirstOrDefault(command => CommandId(command) == id) is { } command)
        {
            return Command(command, question);
        }

        var entry = _entries[id];
        _seen.Add(id);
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
            (_topic, _steps) = (entry, 0);
        }

        if (id is "versions" or "newbuilds" && _asked is { } typed)
        {
            return Supported(typed, entry, question);
        }

        if (entry.Builds is { } builds && !BuildRange.Holds(builds, Build))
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

        // Told to do it and only one of the changes does: then a yes is enough.
        if (HostOrder.IsOne(question) && changes.Where(change => HostOrder.Fits(question, change.Label)).ToList() is [var one])
        {
            _waiting = one.Reply;
            return new HelpAnswer(Fill($"{text} {one.Label}, shall I?"), [.. changes, .. Buttons(when?.Do ?? entry.Do, question)]);
        }

        return new HelpAnswer(Fill(text), [.. changes, .. Buttons(when?.Do ?? entry.Do, question)], Check: !entry.Chat && entry.Id != "tour");
    }

    /// <summary>Whether the build in the question works, instead of the whole list.</summary>
    private HelpAnswer Supported(Version build, HelpEntry entry, string question)
    {
        var name = Name(build);
        return KnownBuilds.SupportOf(build) switch
        {
            BuildSupport.Full => new HelpAnswer($"Yes, {name} is supported.", Buttons(["ask:build", "ask:getbuild"], question), Check: true),
            BuildSupport.InProgress => new HelpAnswer($"{name} is in development right now. You can try it, but parts of it won't work yet.", Buttons(["ask:build", "ask:newbuilds"], question), Check: true),
            _ => new HelpAnswer(Fill($"No, not {name}. {(build > KnownBuilds.Newest ? "That one is newer than what we're at. " : "")}What works: {{support}}."), Buttons(entry.Do, question), Check: true),
        };
    }

    private static string Name(Version build) => build.Build > 0 ? build.ToString() : build is { Major: 1 } ? $"1.{build.Minor}" : $"{build.Major}.{build.Minor:00}";

    /// <summary>The build this answer is about.</summary>
    private Version? Build => _asked ?? _state.BuildVersion;

    /// <summary>"That didn't help": the topic's next step, then the check for known problems, then a report for people.</summary>
    private HelpAnswer StillBroken(HelpEntry no, string question)
    {
        var topic = _topic;
        if (topic is { More: { } more } && _steps < more.Length)
        {
            return new HelpAnswer(Fill(more[_steps++]), [.. Buttons([.. topic.Do ?? [], .. _steps == more.Length ? (string[])["report"] : []], question).Take(4)], Check: true);
        }

        _topic = null;
        return topic switch
        {
            { More: not null } => new HelpAnswer(Pick(no.Id, no.Say!), Buttons(no.Do, question)),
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
                : new HelpAnswer(Fill("Home says: {status}."), Buttons(["fix", "go:Logs", "report"], question), Check: true);
        }

        if (_state.Error.Length > 0)
        {
            return Shown(_state.Error) is { } said ? Known(said)
                : new HelpAnswer(Fill($"The launcher says: {_state.Error}"), Buttons(["go:Logs", "report"], question), Check: true);
        }

        var logged = Logged(_state.LauncherLog);
        var updates = Shown(_state.UpdateProblem);
        if ((Shown(_state.Status) ?? logged.FirstOrDefault(hit => !hit.Over && !hit.Trouble.Minor).Trouble ?? (updates is { Minor: false } ? updates : null)) is { } now)
        {
            return Known(now);
        }

        if (_state.HostingRefusal.Length > 0)
        {
            return new HelpAnswer(Fill($"The servers can't run there: {_state.HostingRefusal}."), Buttons(["go:Servers", "ask:servers"], question), Check: true);
        }

        if (_state.ServerFailed)
        {
            return new HelpAnswer(_data.ServerDown, Buttons(["go:Servers", "ask:servercrash", "report"], question), Check: true);
        }

        if (past && logged.FirstOrDefault(hit => hit is { Over: true, Trouble.Was: not null }).Trouble is { } earlier)
        {
            return new HelpAnswer(earlier.Was!, Buttons(["report"], question));
        }

        var minor = updates ?? logged.FirstOrDefault(hit => !hit.Over).Trouble;
        return new HelpAnswer(Fill(Pick("fine", _data.Fine)) + (minor is null ? "" : $" {_data.SmallTrouble}{minor.Say}"), Buttons([.. minor?.Do ?? [], "go:Logs", "report"], question));

        HelpAnswer Known(HelpTrouble trouble) => new(trouble.Say, Buttons(trouble.Do, question), Check: true);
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
        var here = _data.Events.Where(live => Build is not null && BuildRange.Holds(live.Builds, Build)).ToList();
        if (here.Count == 1)
        {
            return EventAsync(here[0], question, cancel);
        }

        var names = (here.Count > 0 ? here : [.. _data.Events]).Select(live => $"{live.Name} ({BuildRange.Text(live.Builds)})");
        return Task.FromResult(new HelpAnswer(Fill(here.Count > 0 || Build is null ? _data.EventAnswers.Several : _data.EventAnswers.None).Replace("{list}", string.Join(", ", names)), [], Check: false));
    }

    private async Task<HelpAnswer> EventAsync(HelpEvent live, string question, CancellationToken cancel)
    {
        _topic = _entries["events"];
        Answered.Add(EventId(live));
        if (!BuildRange.Holds(live.Builds, _state.BuildVersion))
        {
            return new HelpAnswer(Fill($"{live.Name} is on {BuildRange.Text(live.Builds)}, and you've picked {_state.Build?.Replace("Fortnite ", "") ?? "none"}. Change the build on Home first."), Buttons(["go:Home"], question));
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
                "report" when _told is not null => new HelpAction(_data.Doing[kind], Now(Report)),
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
        if (!BuildRange.Holds(command.Builds, Build))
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
        _ when word.StartsWith("build>=", StringComparison.Ordinal) => Build is { } build && build >= Version.Parse(word[7..]),
        _ when word.StartsWith("build<", StringComparison.Ordinal) => Build is { } build && build < Version.Parse(word[6..]),
        _ => throw new FormatException($"answers.json: unknown condition {word}"),
    });

    private string Fill(string text)
    {
        var name = _state.PlayerName.Split('@')[0].Trim();
        text = text.Replace("{name}", name.Length > 0 ? name : "you").Replace("{build}", _asked is { } typed ? Name(typed) : _state.Build is { } build ? build.Replace("Fortnite ", "") : "your build")
            .Replace("{backend}", End(_state.BackendSummary)).Replace("{servers}", End(_state.ServersSummary)).Replace("{support}", End(_state.Support))
            .Replace("{status}", End(_state.Status)).Replace("{streak}", _state.StreakDays == 1 ? "1 day" : $"{_state.StreakDays} days in a row");
        return Private(text);

        static string End(string part) => part.Trim().TrimEnd('.', '…');
    }

    /// <summary>A status or an error can name a friend's address or a folder of this PC; he doesn't repeat them.</summary>
    internal static string Private(string text) => Folder().Replace(Address().Replace(text, "that address"), "that folder");

    /// <summary>"How?", "where exactly", "can you do that for me": nothing in it but pointing at what was said.</summary>
    [GeneratedRegex(@"^\W*(?:(?:and|so|but|ok|okay|then)\s+)*(?:how|where|why|show me|(?:can|could) (?:you|u) (?:do|show|explain))(?:\s+(?:exactly|do|does|is|are|should|can|i|you|u|me|it|that|this|them|there|to|for|again|then|next|now|click|find|get|type|turn|put|go|open|on))*\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex Pointing();

    [GeneratedRegex(@"\b(?:still|not|nope|nothing|no|tried|same|isn'?t|didn'?t|doesn'?t|won'?t|can'?t|cannot|don'?t)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Failed();

    [GeneratedRegex(@"\bstill\b", RegexOptions.IgnoreCase)]
    private static partial Regex Still();

    [GeneratedRegex(@"^\s*(?:and|what about|how about|wat about|n|or|but|also|ok and|what if)\b[\s,]*", RegexOptions.IgnoreCase)]
    private static partial Regex FollowUp();

    [GeneratedRegex(@"^\s*(?:on|in|for|with)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OnBuild();

    /// <summary>Where one question ends and the next begins: a mark, or an "and" with a question word behind it.</summary>
    [GeneratedRegex(@"[?!;\n]+|(?<!\d)\.\s+|(?:,|\s)\s*(?:and|also|n|plus)\s+(?:also\s+)?(?=(?:how|what|whats|where|wheres|when|why|who|which|can|could|does|do|is|are|should|will)\b)", RegexOptions.IgnoreCase)]
    private static partial Regex Between();

    [GeneratedRegex(@"^\[[\d:.]+\] ")]
    private static partial Regex Time();

    [GeneratedRegex(@"(?:https?://)?(?:\d{1,3}(?:\.\d{1,3}){3}|\[[0-9a-f:]+\]|(?<=://)[\w.-]+)(?::\d+)?(?:/\S*)?", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    [GeneratedRegex(@"\b[A-Z]:\\[^:*?""<>|\r\n]*(?=[ .,;:)]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Folder();
}
