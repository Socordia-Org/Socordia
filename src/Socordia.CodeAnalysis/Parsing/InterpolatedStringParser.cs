using System.Text;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;

namespace Socordia.CodeAnalysis.Parsing;

// Splits the text of a string literal into literal text and holes. A hole is `$name` or `${expression}`, optionally with
// `,alignment` and `:format` inside the braces. A `\$` is a dollar sign.
public static class InterpolatedStringParser
{
    // True when the literal text contains a hole, so it has to be parsed as an interpolated string.
    public static bool HasHole(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
                continue;
            }

            if (text[i] == '$' && i + 1 < text.Length && IsHoleStart(text[i + 1]))
            {
                return true;
            }
        }

        return false;
    }

    // A hole starts with a letter, an underscore or an opening brace. Anything else keeps the `$` as text.
    private static bool IsHoleStart(char c) => char.IsLetter(c) || c == '_' || c == '{';

    // Finds the end of a `${...}` hole, skipping nested braces and strings inside it. Returns the index of the closing
    // brace, or -1 when the hole is not closed.
    public static int FindClosingBrace(string text, int openIndex)
    {
        var depth = 0;
        for (var i = openIndex; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;
                    if (depth == 0)
                        return i;
                    break;
                case '"':
                    i = SkipString(text, i);
                    if (i < 0)
                        return -1;
                    break;
            }
        }

        return -1;
    }

    // Skips a double-quoted string inside a hole, honouring escapes. Returns the index of its closing quote.
    private static int SkipString(string text, int quoteIndex)
    {
        for (var i = quoteIndex + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
                continue;
            }

            if (text[i] == '"')
                return i;
        }

        return -1;
    }

    // Splits at a top-level `,` or `:` of a `${...}` hole: the expression is what comes before the first top-level `,`
    // or `:`. Parentheses, brackets and braces protect separators; `::` is a path, not a separator.
    public static (string Expression, string? Alignment, string? Format) SplitHole(string inner)
    {
        var depth = 0;
        int alignmentAt = -1;
        int formatAt = -1;

        for (var i = 0; i < inner.Length; i++)
        {
            var c = inner[i];
            if (c is '(' or '[' or '{')
            {
                depth++;
                continue;
            }

            if (c is ')' or ']' or '}')
            {
                depth--;
                continue;
            }

            if (depth != 0)
                continue;

            if (c == ':' && i + 1 < inner.Length && inner[i + 1] == ':')
            {
                i++;
                continue;
            }

            if (c == ',' && alignmentAt < 0 && formatAt < 0)
            {
                alignmentAt = i;
            }
            else if (c == ':' && formatAt < 0)
            {
                formatAt = i;
                break;
            }
        }

        var expressionEnd = alignmentAt >= 0 ? alignmentAt : formatAt >= 0 ? formatAt : inner.Length;
        var expression = inner[..expressionEnd];

        string? alignment = null;
        if (alignmentAt >= 0)
        {
            var alignmentEnd = formatAt >= 0 ? formatAt : inner.Length;
            alignment = inner[(alignmentAt + 1)..alignmentEnd];
        }

        string? format = formatAt >= 0 ? inner[(formatAt + 1)..] : null;

        return (expression, alignment, format);
    }

    // The literal text with escapes applied, plus `\$` as a dollar sign. Other escapes go through the C-style rules.
    public static string UnescapeText(string text)
    {
        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] == '$')
            {
                builder.Append('$');
                i++;
                continue;
            }

            builder.Append(text[i]);
        }

        return NumberLiterals.UnescapeCStyle(builder.ToString());
    }
}
