namespace Core.Launcher;

/// <summary>A button under an answer. The label says what it does.</summary>
/// <param name="Reply">What he says when it was clicked, for a button that goes on talking; <paramref name="Run"/> isn't used then.</param>
public sealed record HelpAction(string Label, Func<Task> Run, Func<Task<HelpAnswer>>? Reply = null);

/// <param name="Known">False when he has no answer; the page then offers the Discord and Send logs.</param>
/// <param name="Check">Ask "did that help?" under it.</param>
public sealed record HelpAnswer(string Text, IReadOnlyList<HelpAction> Actions, bool Known = true, bool Check = false);

/// <summary>Corey's answers. One small interface, so something else could answer behind the same page later.</summary>
public interface IHelp
{
    /// <summary>Questions to pick from; the ones that fit what is wrong right now come first.</summary>
    IReadOnlyList<string> Suggestions { get; }

    /// <summary>Remembers the talk so far. Nothing leaves this PC.</summary>
    Task<HelpAnswer> AskAsync(string question, CancellationToken cancel);

    /// <summary>Opens the Ask Corey page, and asks <paramref name="question"/> there when one is given.</summary>
    void Open(string question = "");

    /// <summary>Raised by <see cref="Open"/>; the page listens.</summary>
    event Action<string>? Opened;
}

/// <summary>One setting of the admin panel he can change himself, on the launcher's own backend only.</summary>
/// <param name="Label">Names the change: "Turn on Chapter 1 bots".</param>
/// <param name="Now">What the setting is before it, as a sentence, or empty.</param>
public sealed record AdminAction(string Id, string Label, string Now = "");

/// <param name="Now">What the setting reads after the change.</param>
/// <param name="Undo">Puts it back; null when it can't be.</param>
public sealed record AdminResult(bool Done, string Now, HelpAction? Undo);

public interface IAdminActions
{
    /// <summary>
    /// The changes to <paramref name="settings"/> (answers.json's "change:") that make a difference now, from what they are
    /// set to: none on a friend's backend or while ours isn't running. A number or a name in the question picks a value.
    /// </summary>
    Task<IReadOnlyList<AdminAction>> OffersAsync(IReadOnlyList<string> settings, string question, CancellationToken cancel);

    /// <summary>Only ever called from a click on a button that carries the action's label.</summary>
    Task<AdminResult> DoAsync(AdminAction action, CancellationToken cancel);

    /// <summary>What "give Bob 500 V-Bucks" would change, or null when the sentence is no order. Changes nothing.</summary>
    Task<AdminOrder?> OrderAsync(string typed, CancellationToken cancel) => Task.FromResult<AdminOrder?>(null);
}

/// <summary>An order, understood: what it would change, or what is in the way.</summary>
/// <param name="Text">What is set now and what would be, or which one he needs to know.</param>
/// <param name="Change">Waits for a yes; null when there is nothing to change.</param>
/// <param name="Choices">The ones it could mean; each picks one and asks again.</param>
/// <param name="Page">The panel page it is on, "#/shop".</param>
public sealed record AdminOrder(string Text, AdminChange? Change = null, IReadOnlyList<AdminChoice>? Choices = null, string? Page = null);

/// <param name="Label">Names the change: "V-Bucks of Bob: 700".</param>
public sealed record AdminChange(string Label, Func<CancellationToken, Task<AdminResult>> DoAsync);

public sealed record AdminChoice(string Label, Func<CancellationToken, Task<AdminOrder>> PickAsync);
