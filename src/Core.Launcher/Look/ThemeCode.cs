using System.Text;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>
/// A gradient as a short code to send to a friend: CORE-XXXXXXXX-XXXXXXXX-XXXXXXXX-XXXXXXXX. Inside are a version, the six
/// colours and a check byte, in Crockford's base 32 (no I, L, O or U, so it survives being typed over).
/// </summary>
public static class ThemeCode
{
    private const string Letters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const string Start = "CORE";
    private const byte Version = 1;
    private const int Bytes = 20;

    public static string Write(GradientTheme theme)
    {
        var bytes = new byte[Bytes];
        bytes[0] = Version;
        var at = 1;
        foreach (var color in theme.Colors)
        {
            (bytes[at], bytes[at + 1], bytes[at + 2]) = (color.R, color.G, color.B);
            at += 3;
        }

        bytes[at] = Check(bytes);
        var code = new StringBuilder(Start);
        for (var letter = 0; letter < Bytes * 8 / 5; ++letter)
        {
            if (letter % 8 == 0)
            {
                code.Append('-');
            }

            var value = 0;
            for (var bit = letter * 5; bit < letter * 5 + 5; ++bit)
            {
                value = value << 1 | bytes[bit / 8] >> 7 - bit % 8 & 1;
            }

            code.Append(Letters[value]);
        }

        return code.ToString();
    }

    /// <summary>The six colours, or null when it isn't a whole code. Small letters, spaces and missing dashes are fine.</summary>
    public static Color[]? Read(string? code)
    {
        var letters = new string([.. (code ?? "").ToUpperInvariant().Where(char.IsAsciiLetterOrDigit)]);
        if (letters.StartsWith(Start, StringComparison.Ordinal))
        {
            letters = letters[Start.Length..];
        }

        if (letters.Length != Bytes * 8 / 5)
        {
            return null;
        }

        var bytes = new byte[Bytes];
        for (var letter = 0; letter < letters.Length; ++letter)
        {
            var value = Letters.IndexOf(letters[letter] switch { 'O' => '0', 'I' or 'L' => '1', var other => other });
            if (value < 0)
            {
                return null;
            }

            for (var bit = 0; bit < 5; ++bit)
            {
                var place = letter * 5 + bit;
                bytes[place / 8] |= (byte)((value >> 4 - bit & 1) << 7 - place % 8);
            }
        }

        return bytes[0] == Version && bytes[^1] == Check(bytes)
            ? [.. Enumerable.Range(0, 6).Select(color => Color.FromRgb(bytes[color * 3 + 1], bytes[color * 3 + 2], bytes[color * 3 + 3]))]
            : null;
    }

    private static byte Check(byte[] bytes)
    {
        var sum = 7;
        for (var index = 0; index < Bytes - 1; ++index)
        {
            sum = sum * 31 + bytes[index] & 0xFFFFFF;
        }

        return (byte)(sum ^ sum >> 8 ^ sum >> 16);
    }
}
