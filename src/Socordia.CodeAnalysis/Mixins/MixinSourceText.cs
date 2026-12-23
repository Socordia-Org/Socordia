using Attribute = Socordia.CodeAnalysis.AST.Attribute;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Mixins.Templates;

namespace Socordia.CodeAnalysis.Mixins;

// The textual markers a mixin declaration carries and that are not code: `$rule` blocks, which only the expander
// reads, and the nesting a marker needs to find its end.
public static class MixinSourceText
{
    // The rules a mixin declares with `$rule(side, Type, …) { … }`. A rule names the side it belongs to (`write`,
    // `read`, …) and the declared types it applies to; `*[]` matches every array and `*` every other type.
    public static IReadOnlyList<ScannedRule> RulesOf(string source)
    {
        var rules = new List<ScannedRule>();
        var index = 0;

        while (index < source.Length)
        {
            var start = source.IndexOf("$rule(", index, StringComparison.Ordinal);

            if (start < 0)
                break;

            var close = MatchingParenthesis(source, start + "$rule(".Length - 1);
            var open = close < 0 ? -1 : NextOutsideString(source, close + 1, '{');

            if (close < 0 || open < 0)
                break;

            var end = MatchingBrace(source, open);

            if (end < 0)
                break;

            var arguments = SplitArguments(source[(start + "$rule(".Length)..close]);

            if (arguments.Count >= 2)
                rules.Add(new ScannedRule(arguments[0], [.. arguments.Skip(1)], source[(open + 1)..end], start,
                    end + 1));

            index = end + 1;
        }

        return rules;
    }

    // The sides that a `$code(side, …)` placeholder in the source asks for. Placeholders in strings and comments do
    // not count, since they are text, not template code.
    public static IReadOnlySet<string> CodeSidesOf(string source)
    {
        const string marker = "$code(";
        var sides = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 0; index < source.Length; index++)
        {
            if (source[index] is '"' or '\'')
            {
                index = SkipString(source, index);
                continue;
            }

            if (source[index] == '/' && index + 1 < source.Length && source[index + 1] is '/' or '*')
            {
                index = SkipComment(source, index);
                continue;
            }

            if (!source.AsSpan(index).StartsWith(marker, StringComparison.Ordinal))
                continue;

            var close = MatchingParenthesis(source, index + marker.Length - 1);
            if (close < 0)
                continue;

            var arguments = SplitArguments(source[(index + marker.Length)..close]);
            if (arguments.Count > 0)
                sides.Add(arguments[0]);

            index = close;
        }

        return sides;
    }

    private static int SkipString(string source, int index)
    {
        var quote = source[index];

        for (index++; index < source.Length; index++)
        {
            if (source[index] == '\\')
                index++;
            else if (source[index] == quote)
                return index;
        }

        return source.Length;
    }

    private static int SkipComment(string source, int index)
    {
        if (source[index + 1] == '/')
        {
            var end = source.IndexOfAny(['\n', '\r'], index + 2);
            return end < 0 ? source.Length : end;
        }

        var close = source.IndexOf("*/", index + 2, StringComparison.Ordinal);
        return close < 0 ? source.Length : close + 1;
    }

    private static int MatchingParenthesis(string source, int open)
    {
        var depth = 0;

        for (var index = open; index < source.Length; index++)
        {
            switch (source[index])
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;

                    if (depth == 0)
                        return index;

                    break;
                case '"' or '\'':
                    var quote = source[index];

                    for (index++; index < source.Length && source[index] != quote; index++)
                    {
                        if (source[index] == '\\')
                            index++;
                    }

                    break;
            }
        }

        return -1;
    }

    private static int NextOutsideString(string source, int start, char target)
    {
        for (var index = start; index < source.Length; index++)
        {
            if (source[index] == target)
                return index;

            if (source[index] is '"' or '\'')
            {
                var quote = source[index];

                for (index++; index < source.Length && source[index] != quote; index++)
                {
                    if (source[index] == '\\')
                        index++;
                }
            }
        }

        return -1;
    }

    // Commas inside nested angle brackets, parentheses, brackets or braces belong to a single argument, so a generic
    // type such as `Dictionary<string, i32>` stays one.
    private static List<string> SplitArguments(string text)
    {
        var arguments = new List<string>();
        var depth = 0;
        var start = 0;

        for (var index = 0; index < text.Length; index++)
        {
            switch (text[index])
            {
                case '(' or '[' or '{' or '<':
                    depth++;
                    break;
                case ')' or ']' or '}' or '>':
                    depth--;
                    break;
                case ',' when depth == 0:
                    AddArgument(arguments, text[start..index]);
                    start = index + 1;
                    break;
                case '"' or '\'':
                    var quote = text[index];

                    for (index++; index < text.Length && text[index] != quote; index++)
                    {
                        if (text[index] == '\\')
                            index++;
                    }

                    break;
            }
        }

        AddArgument(arguments, text[start..]);
        return arguments;
    }

    private static void AddArgument(List<string> arguments, string argument)
    {
        var trimmed = argument.Trim();

        if (trimmed.Length > 0)
            arguments.Add(trimmed);
    }

    // The brace that closes the one at `open`, skipping braces inside a string.
    public static int MatchingBrace(string source, int open)
    {
        var depth = 0;

        for (var index = open; index < source.Length; index++)
        {
            switch (source[index])
            {
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;

                    if (depth == 0)
                        return index;

                    break;
                case '"' or '\'':
                    var quote = source[index];

                    for (index++; index < source.Length && source[index] != quote; index++)
                    {
                        if (source[index] == '\\')
                            index++;
                    }

                    break;
            }
        }

        return -1;
    }

    // The separator of a `$fields("…")` marker, read from the text after it, or null when there is none. The position
    // moves past the separator, so the block is looked for after it.
    public static string? ReadSeparator(string source, ref int after)
    {
        var cursor = after;

        while (cursor < source.Length && char.IsWhiteSpace(source[cursor]))
            cursor++;

        if (cursor >= source.Length || source[cursor] != '(')
            return null;

        var close = source.IndexOf(')', cursor);

        if (close < 0)
            return null;

        var separator = source[(cursor + 1)..close].Trim();

        if (separator.Length >= 2 && (separator[0] == '"' || separator[0] == '\'') && separator[^1] == separator[0])
            separator = separator[1..^1];

        after = close + 1;

        return separator;
    }

    // The declaration as written, with the attributes that precede it: they are what the target gains as well.
    public static string? DeclarationSource(AST.Declarations.MixinDeclaration mixin, string text)
    {
        if (mixin.Span is not { } span || span.Start < 0 || span.End > text.Length)
            return null;

        // Body attributes are already inside the declaration's span; only the attributes before the keyword are added.
        var attributes = string.Concat(mixin.Attributes
            .Where(attribute => attribute.Span is not { } attributeSpan || attributeSpan.End <= span.Start)
            .Select(attribute => AttributeText(attribute, text) + "\n"));
        return attributes + text[span.Start..span.End];
    }

    public static bool TextPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    // An attribute as it is written, with the `@` and its arguments. A string argument keeps its quotes.
    public static string AttributeText(Attribute attribute, string? documentText = null)
    {
        if (documentText is not null && attribute.Span is { } span
            && span.Start >= 0 && span.End <= documentText.Length)
            return documentText[span.Start..span.End].Trim();

        var arguments = attribute.Children.Select(ArgumentText).ToList();

        return "@" + attribute.Name + (arguments.Count > 0 ? "(" + string.Join(", ", arguments) + ")" : string.Empty);
    }

    // The literal values of an attribute's arguments, as compile-time logic compares them.
    public static IReadOnlyList<string> AttributeArguments(Attribute attribute) =>
        [.. attribute.Children.Select(argument => argument switch
        {
            AST.Literals.LiteralNode literal => LiteralText(literal.Value),
            _ => argument.ToString() ?? string.Empty
        })];

    private static string ArgumentText(AstNode argument) =>
        argument is AST.Literals.LiteralNode literal ? LiteralSource(literal.Value) : argument.ToString() ?? string.Empty;

    private static string LiteralText(object? value) => value switch
    {
        null => "null",
        bool flag => flag ? "true" : "false",
        string text => text,
        IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    private static string LiteralSource(object? value) => value is string text
        ? "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n")
              .Replace("\t", "\\t") + "\""
        : LiteralText(value);
}
