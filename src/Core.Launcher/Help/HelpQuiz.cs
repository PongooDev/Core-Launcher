namespace Core.Launcher;

/// <summary>What the quiz says and asks: answers.json's "quiz". {right}, {score} and {asked} are filled in.</summary>
public sealed record QuizData(
    string[] Right,
    string[] Wrong,
    string Score,
    string Answered,
    string None,
    string[] All,
    string[] Many,
    string[] Few,
    QuizQuestion[] Questions);

/// <param name="Why">Said after either answer.</param>
/// <param name="Source">Where the fact was checked.</param>
public sealed record QuizQuestion(string Ask, string Right, string[] Wrong, string Why, string Source);

/// <summary>Corey's quiz about the seasons: three answers a question, none twice until all were asked. The score lasts as long as the launcher runs.</summary>
public sealed class HelpQuiz(QuizData data, Random random, Func<string, string[], string> pick)
{
    private readonly Queue<QuizQuestion> _next = new();
    private Round? _open;

    public int Asked { get; private set; }

    public int Score { get; private set; }

    public HelpAnswer Next()
    {
        if (_next.Count == 0)
        {
            foreach (var question in data.Questions.OrderBy(_ => random.Next()))
            {
                _next.Enqueue(question);
            }
        }

        var round = new Round(_next.Dequeue());
        _open = round;
        var options = round.Question.Wrong.Append(round.Question.Right).OrderBy(_ => random.Next());
        return new HelpAnswer(round.Question.Ask, [.. options.Select(option => new HelpAction(option, () => Task.CompletedTask, () => Task.FromResult(Choose(round, option))))]);
    }

    /// <summary>The answer typed instead of clicked, or null when the question isn't one of the open question's options.</summary>
    public HelpAnswer? Typed(string text)
    {
        if (_open is not { } round)
        {
            return null;
        }

        var typed = Plain(text);
        var options = round.Question.Wrong.Append(round.Question.Right).ToList();
        var said = options.Where(option => Plain(option) == typed).ToList();
        if (said.Count == 0 && typed.Length > 3)
        {
            said = [.. options.Where(option => Plain(option).Split(' ').Contains(typed))];
        }

        return said.Count == 1 ? Choose(round, said[0]) : null;
    }

    /// <summary>How it went so far; the open question is dropped.</summary>
    public HelpAnswer Stop()
    {
        _open = null;
        return Result(Asked == 0 ? "Start the quiz" : "One more");
    }

    public HelpAnswer Standing() => Result("Next question");

    private HelpAnswer Result(string again)
    {
        var text = Asked == 0 ? data.None : Fill(Score == Asked ? pick("quiz.all", data.All) : Score * 2 >= Asked ? pick("quiz.many", data.Many) : pick("quiz.few", data.Few));
        return new HelpAnswer(text, [Go(again)]);
    }

    private HelpAnswer Choose(Round round, string option)
    {
        if (round.Done)
        {
            return new HelpAnswer(data.Answered, [Go("Next question")]);
        }

        round.Done = true;
        if (_open == round)
        {
            _open = null;
        }

        ++Asked;
        var right = option == round.Question.Right;
        Score += right ? 1 : 0;
        var said = right ? pick("quiz.right", data.Right) : pick("quiz.wrong", data.Wrong).Replace("{right}", round.Question.Right.TrimEnd('.'));
        return new HelpAnswer($"{said} {round.Question.Why} {Fill(data.Score)}", [Go("Next question"), new HelpAction("Enough", () => Task.CompletedTask, () => Task.FromResult(Stop()))]);
    }

    private HelpAction Go(string label) => new(label, () => Task.CompletedTask, () => Task.FromResult(Next()));

    private string Fill(string text) => text.Replace("{score}", Score.ToString()).Replace("{asked}", Asked.ToString());

    private static string Plain(string text)
    {
        var words = new string([.. text.ToLowerInvariant().Select(letter => char.IsLetterOrDigit(letter) || letter == '.' ? letter : ' ')]);
        return string.Join(' ', words.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => word.TrimEnd('.')).Where(word => word is not ("the" or "a" or "an" or "")));
    }

    private sealed class Round(QuizQuestion question)
    {
        public QuizQuestion Question { get; } = question;

        public bool Done { get; set; }
    }
}
