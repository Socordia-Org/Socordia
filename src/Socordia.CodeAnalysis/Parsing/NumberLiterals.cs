using System.Globalization;
using System.Text;

namespace Socordia.CodeAnalysis.Parsing;

// The number and string literal rules of the lexer: underscores are digit separators, and a literal can be written with
// C-style escape sequences. The callers rely on these rules, so they are kept here instead of in a library.
public static class NumberLiterals
{
    // Parses the digits of an integer in the given base. Underscores are skipped. The whole text must be digits, so a
    // suffix or a stray character makes the parse fail.
    public static bool TryParseInt(string text, int radix, out int value)
    {
        value = 0;
        var digits = text.Replace("_", string.Empty);
        if (digits.Length == 0)
        {
            return false;
        }

        long accumulated = 0;
        foreach (var c in digits)
        {
            var digit = DigitValue(c);
            if (digit < 0 || digit >= radix)
            {
                return false;
            }

            accumulated = (accumulated * radix) + digit;
            if (accumulated > int.MaxValue)
            {
                return false;
            }
        }

        value = (int)accumulated;
        return true;
    }

    // Parses an unsigned integer in the given base, with the same underscore rule as TryParseInt.
    public static bool TryParseUInt(string text, int radix, out ulong value)
    {
        value = 0;
        var digits = text.Replace("_", string.Empty);
        if (digits.Length == 0)
        {
            return false;
        }

        ulong accumulated = 0;
        foreach (var c in digits)
        {
            var digit = DigitValue(c);
            if (digit < 0 || digit >= radix)
            {
                return false;
            }

            var next = (accumulated * (ulong)radix) + (ulong)digit;
            if (next / (ulong)radix != accumulated && accumulated != 0)
            {
                return false;
            }

            accumulated = next;
        }

        value = accumulated;
        return true;
    }

    // Parses a hexadecimal literal such as `0xFF`, with or without the prefix. Underscores are skipped.
    public static bool TryParseHex(string text, out int value)
    {
        var digits = text.Replace("_", string.Empty);
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            digits = digits[2..];
        }

        return TryParseInt(digits, 16, out value);
    }

    // Parses a decimal floating point literal. Returns NaN when the text is not a number, so callers can test it.
    public static double ParseDouble(string text)
    {
        return double.TryParse(text.Replace("_", string.Empty), NumberStyles.Float, CultureInfo.InvariantCulture,
            out var value)
            ? value
            : double.NaN;
    }

    // Replaces each C-style escape sequence (`\n`, `\t`, `\\`, `\"`, `\'`, `\0`, `\r`) with the character it names. An
    // unknown escape keeps its backslash, so a literal is never silently changed.
    public static string UnescapeCStyle(string text)
    {
        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '\\' || i + 1 >= text.Length)
            {
                result.Append(c);
                continue;
            }

            var next = text[++i];
            if (EscapeFor(next) is { } mapped)
            {
                result.Append(mapped);
            }
            else
            {
                result.Append('\\').Append(next);
            }
        }

        return result.ToString();
    }

    private static char? EscapeFor(char c) => c switch
    {
        'n' => '\n',
        'r' => '\r',
        't' => '\t',
        '0' => '\0',
        '\\' => '\\',
        '"' => '"',
        '\'' => '\'',
        _ => null,
    };

    private static int DigitValue(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'z' => c - 'a' + 10,
        >= 'A' and <= 'Z' => c - 'A' + 10,
        _ => -1,
    };
}
