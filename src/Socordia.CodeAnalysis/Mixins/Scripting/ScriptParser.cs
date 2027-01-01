using System.Text.RegularExpressions;

namespace Socordia.CodeAnalysis.Mixins.Scripting;

// Reads the code of a scripted member or quote: code that is copied, and the `$` constructs that are run.
internal static class ScriptParser
{
    // A parameterized quote: `$let name = $quote(a: string, b: type) { ... };`.
    public static ScriptQuote ParseQuote(string source)
    {
        var match = Regex.Match(source, @"\$(?:let|const)\s+\$?(\w+)\s*=\s*\$quote\s*\(");
        var open = match.Index + match.Length - 1;
        var close = Matching(source, open);
        var brace = source.IndexOf('{', close + 1);
        var end = Matching(source, brace);
        var parameters = SplitArguments(source[(open + 1)..close])
            .Select(parameter => parameter.Split(':')[0].Trim().TrimStart('$'))
            .ToList();

        return new ScriptQuote(match.Groups[1].Value, parameters, Parse(source[(brace + 1)..end]));
    }

    public static IReadOnlyList<ScriptNode> Parse(string source)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        var nodes = new List<ScriptNode>();
        var start = 0;
        var index = 0;

        while (index < source.Length)
        {
            var skipped = SkipTrivia(source, index);
            if (skipped > index)
            {
                index = skipped;
                continue;
            }

            if (source[index] != '$')
            {
                index++;
                continue;
            }

            if (index > start)
                nodes.Add(new ScriptText(source[start..index]));

            var before = index;
            nodes.Add(ParseConstruct(source, ref index));
            if (index <= before)
                throw new ScriptException("A '$' construct is not complete.");

            start = index;
        }

        if (source.Length > start)
            nodes.Add(new ScriptText(source[start..]));

        return nodes;
    }

    private static ScriptNode ParseConstruct(string source, ref int index)
    {
        var cursor = index + 1;

        if (cursor < source.Length && source[cursor] == '(')
        {
            var closing = Matching(source, cursor);
            index = closing + 1;
            return new ScriptInterpolation(source[(cursor + 1)..closing]);
        }

        var name = Word(source, ref cursor);

        switch (name)
        {
            case "":
                throw new ScriptException("'$' needs a name.");
            case "let" or "set":
            {
                SkipSpaces(source, ref cursor);
                if (cursor < source.Length && source[cursor] == '$')
                    cursor++;

                var variable = Word(source, ref cursor);
                SkipSpaces(source, ref cursor);
                if (variable.Length == 0 || cursor >= source.Length || source[cursor] != '=')
                    throw new ScriptException($"'${name}' needs a name and a value.");

                var end = FindAtDepthZero(source, cursor + 1, ';');
                var expression = source[(cursor + 1)..end].Trim();
                index = end + 1;
                return name == "let"
                    ? new ScriptDeclare(variable, expression)
                    : new ScriptAssign(variable, expression);
            }
            case "if":
                return ParseIf(source, cursor, ref index);
            case "for":
            {
                SkipSpaces(source, ref cursor);
                var variable = Word(source, ref cursor);
                SkipSpaces(source, ref cursor);
                if (Word(source, ref cursor) != "in")
                    throw new ScriptException("'$for' is written '$for name in expression { ... }'.");

                var (expression, body) = HeadAndBlock(source, cursor, ref index);
                return new ScriptFor(variable, expression, body);
            }
            case "splice" or "error" or "warning":
            {
                SkipSpaces(source, ref cursor);
                var closing = Matching(source, cursor);
                var inner = source[(cursor + 1)..closing];
                var end = closing + 1;
                if (end < source.Length && source[end] == ';')
                    end++;

                index = end;
                if (name != "splice")
                    return new ScriptCall($"{name}({inner})");

                var arguments = SplitArguments(inner);
                if (arguments.Count == 0)
                    throw new ScriptException("'$splice' needs the name of a quoted fragment.");

                return new ScriptSplice(arguments[0].TrimStart('$'), arguments.Skip(1).ToList());
            }
        }

        if (cursor < source.Length && source[cursor] == '(')
        {
            var closing = Matching(source, cursor);
            var call = source[(index + 1)..(closing + 1)];
            index = closing + 1;
            return new ScriptInterpolation(call);
        }

        index = cursor;
        return new ScriptInterpolation(name);
    }

    private static ScriptIf ParseIf(string source, int cursor, ref int index)
    {
        var (condition, then) = HeadAndBlock(source, cursor, ref index);
        var next = index;
        SkipSpaces(source, ref next);

        if (next >= source.Length || source[next] != '$')
            return new ScriptIf(condition, then, []);

        var word = next + 1;
        if (Word(source, ref word) != "else")
            return new ScriptIf(condition, then, []);

        SkipSpaces(source, ref word);
        var branch = word < source.Length && source[word] == '$' ? word + 1 : word;

        if (Word(source, ref branch) == "if")
        {
            var nested = ParseIf(source, branch, ref index);
            return new ScriptIf(condition, then, [nested]);
        }

        var end = Matching(source, word);
        index = end + 1;
        return new ScriptIf(condition, then, Parse(source[(word + 1)..end]));
    }

    private static (string Head, IReadOnlyList<ScriptNode> Body) HeadAndBlock(string source, int cursor, ref int index)
    {
        var brace = FindAtDepthZero(source, cursor, '{');
        var end = Matching(source, brace);
        index = end + 1;
        return (source[cursor..brace].Trim(), Parse(source[(brace + 1)..end]));
    }

    private static IReadOnlyList<string> SplitArguments(string text)
    {
        var result = new List<string>();
        var start = 0;

        while (start < text.Length)
        {
            var comma = FindAtDepthZero(text, start, ',', required: false);
            result.Add(text[start..comma].Trim());
            start = comma + 1;
        }

        return result;
    }

    private static int FindAtDepthZero(string source, int start, char wanted, bool required = true)
    {
        var depth = 0;

        for (var index = start; index < source.Length; index++)
        {
            var skipped = SkipTrivia(source, index);
            if (skipped > index)
            {
                index = skipped - 1;
                continue;
            }

            var current = source[index];
            if (current == wanted && depth == 0)
                return index;

            if (current is '(' or '[' or '{')
                depth++;
            else if (current is ')' or ']' or '}')
                depth--;
        }

        return required ? throw new ScriptException($"'{wanted}' is missing.") : source.Length;
    }

    // The position of the bracket that closes the one at `open`.
    private static int Matching(string source, int open)
    {
        if (open < 0 || open >= source.Length)
            throw new ScriptException("A bracket is missing.");

        var depth = 0;

        for (var index = open; index < source.Length; index++)
        {
            var skipped = SkipTrivia(source, index);
            if (skipped > index)
            {
                index = skipped - 1;
                continue;
            }

            if (source[index] is '(' or '[' or '{')
                depth++;
            else if (source[index] is ')' or ']' or '}' && --depth == 0)
                return index;
        }

        throw new ScriptException("A bracket is not closed.");
    }

    // The position after the string or comment that starts at `index`, or `index` when none starts there.
    private static int SkipTrivia(string source, int index)
    {
        var current = source[index];

        if (current is '"' or '\'')
        {
            for (var end = index + 1; end < source.Length; end++)
            {
                if (source[end] == '\\')
                    end++;
                else if (source[end] == current)
                    return end + 1;
            }

            return source.Length;
        }

        if (current == '/' && index + 1 < source.Length && source[index + 1] == '/')
        {
            var end = source.IndexOf('\n', index);
            return end < 0 ? source.Length : end + 1;
        }

        return index;
    }

    private static void SkipSpaces(string source, ref int index)
    {
        while (index < source.Length && char.IsWhiteSpace(source[index]))
            index++;
    }

    private static string Word(string source, ref int index)
    {
        var start = index;
        while (index < source.Length && (char.IsLetterOrDigit(source[index]) || source[index] == '_'))
            index++;

        return source[start..index];
    }
}
