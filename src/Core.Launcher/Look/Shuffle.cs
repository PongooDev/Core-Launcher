namespace Core.Launcher;

/// <summary>Random, but never the same twice in a row.</summary>
public static class Shuffle
{
    /// <summary>One of <paramref name="names"/> other than <paramref name="last"/>; the only one when there is just one, null when there is none.</summary>
    public static string? Next(IReadOnlyList<string> names, string? last, Random random)
    {
        var others = names.Where(name => !name.Equals(last, StringComparison.OrdinalIgnoreCase)).ToArray();
        return others.Length > 0 ? others[random.Next(others.Length)] : names.FirstOrDefault();
    }
}
