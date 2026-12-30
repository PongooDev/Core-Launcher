using Core.Launcher.Hosting.Backend;

namespace Core.Launcher;

/// <summary>What Corey says when the player is back: the words, how much confetti, and what he does.</summary>
public sealed record AfterMatch(string Text, int Confetti, string Animation)
{
    /// <summary>A game closed sooner than this wasn't played; about it he says nothing.</summary>
    public static readonly TimeSpan Played = TimeSpan.FromMinutes(3);

    /// <summary>
    /// From the player's numbers before and after; null where the backend didn't tell. He never guesses a result: without
    /// numbers he only says hello.
    /// </summary>
    public static AfterMatch? From(PlayerStats? before, PlayerStats? after, TimeSpan played, Random random)
    {
        if (before is not null && after is not null && after.Matches >= before.Matches)
        {
            var (wins, eliminations, matches) = (after.Wins - before.Wins, after.Eliminations - before.Eliminations, after.Matches - before.Matches);
            if (wins > 0)
            {
                return new(wins == 1 ? Pick(random, "Victory Royale! I knew it.", "You won! Party?", "Number one! Well played.") : $"{wins} wins in one go!", 130, "cheer");
            }

            if (eliminations > 0)
            {
                return new(eliminations == 1 ? "One elimination. Got one!" : $"{eliminations} eliminations. {(eliminations >= 10 ? "Wow." : "Nice.")}", eliminations >= 10 ? 60 : 20, "cheer");
            }

            if (matches > 0)
            {
                return new(Pick(random, "Good game! One more?", "The next one is yours.", "That bus leaves again any time."), 0, "wave");
            }
        }

        return played >= Played ? new(Pick(random, "Welcome back!", "There you are!", "Good to see you again."), 0, "wave") : null;
    }

    private static string Pick(Random random, params string[] lines) => lines[random.Next(lines.Length)];
}
