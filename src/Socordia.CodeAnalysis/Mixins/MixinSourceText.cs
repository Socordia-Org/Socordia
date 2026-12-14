using Socordia.CodeAnalysis.Mixins.Templates;

namespace Socordia.CodeAnalysis.Mixins;

// The textual markers a mixin declaration carries and that are not code: `$rule` blocks, which only the expander
// reads, and the nesting a marker needs to find its end.
public static class MixinSourceText
{
    // The rules a mixin declares with `$rule(side, Type, …) { … }`. A rule names the side it belongs to (`write`,
    // `read`, …) and the declared types it applies to; `*[]` matches every array and `*` every other type.
    public static IReadOnlyList<MixinRuleTemplate> RulesOf(string source)
    {
        var rules = new List<MixinRuleTemplate>();
        var index = 0;

        while (index < source.Length)
        {
            var start = source.IndexOf("$rule(", index, StringComparison.Ordinal);

            if (start < 0)
                break;

            var close = source.IndexOf(')', start);
            var open = source.IndexOf('{', close < 0 ? start : close);

            if (close < 0 || open < 0)
                break;

            var end = MatchingBrace(source, open);

            if (end < 0)
                break;

            var arguments = source[(start + "$rule(".Length)..close]
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            if (arguments.Length >= 2)
                rules.Add(new MixinRuleTemplate(arguments[0], [.. arguments[1..]], source[(open + 1)..end]));

            index = end + 1;
        }

        return rules;
    }

    // The source of the mixin without its `$rule(…) { … }` declarations, which only the expander reads.
    public static string WithoutRules(string source)
    {
        var result = new System.Text.StringBuilder();
        var index = 0;

        while (index < source.Length)
        {
            var start = source.IndexOf("$rule(", index, StringComparison.Ordinal);

            if (start < 0)
            {
                result.Append(source, index, source.Length - index);
                break;
            }

            var close = source.IndexOf(')', start);
            var open = source.IndexOf('{', close < 0 ? start : close);

            if (close < 0 || open < 0)
            {
                result.Append(source, index, source.Length - index);
                break;
            }

            var end = MatchingBrace(source, open);

            if (end < 0)
            {
                result.Append(source, index, source.Length - index);
                break;
            }

            result.Append(source, index, start - index);
            index = end + 1;
        }

        return result.ToString();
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

    public static bool TextPart(char c) => char.IsLetterOrDigit(c) || c == '_';
}
