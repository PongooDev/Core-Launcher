namespace Core.Launcher;

/// <summary>A button under an answer. The label says what it does.</summary>
public sealed record HelpAction(string Label, Func<Task> Run);

/// <param name="Known">False when he has no answer; the page then offers the Discord and Send logs.</param>
public sealed record HelpAnswer(string Text, IReadOnlyList<HelpAction> Actions, bool Known = true);

/// <summary>Corey's answers. One small interface, so something else could answer behind the same page later.</summary>
public interface IHelp
{
    /// <summary>Questions to pick from; the ones that fit what is wrong right now come first.</summary>
    IReadOnlyList<string> Suggestions { get; }

    /// <summary>Remembers the talk so far. Nothing leaves this PC.</summary>
    Task<HelpAnswer> AskAsync(string question, CancellationToken cancel);
}

/// <summary>One setting of the admin panel he can change himself, on the launcher's own backend only.</summary>
/// <param name="Label">Names the change: "Turn on Chapter 1 bots".</param>
public sealed record AdminAction(string Id, string Label);

/// <param name="Now">What the setting reads after the change.</param>
/// <param name="Undo">Puts it back; null when it can't be.</param>
public sealed record AdminResult(bool Done, string Now, HelpAction? Undo);

public interface IAdminActions
{
    /// <summary>The changes that can be made now: none on a friend's backend or while ours isn't running.</summary>
    Task<IReadOnlyList<AdminAction>> AvailableAsync(CancellationToken cancel);

    /// <summary>Only ever called from a click on a button that carries the action's label.</summary>
    Task<AdminResult> DoAsync(AdminAction action, CancellationToken cancel);
}

public sealed class NoHelp : IHelp
{
    public IReadOnlyList<string> Suggestions { get; } = ["How do I start playing?", "Why can't I press Play?", "How do I play with a friend?"];

    public Task<HelpAnswer> AskAsync(string question, CancellationToken cancel) =>
        Task.FromResult(new HelpAnswer("I don't know that one yet. Somebody on the Discord will.", [], Known: false));
}

public sealed class NoAdminActions : IAdminActions
{
    public Task<IReadOnlyList<AdminAction>> AvailableAsync(CancellationToken cancel) => Task.FromResult<IReadOnlyList<AdminAction>>([]);

    public Task<AdminResult> DoAsync(AdminAction action, CancellationToken cancel) => Task.FromResult(new AdminResult(false, "", null));
}
