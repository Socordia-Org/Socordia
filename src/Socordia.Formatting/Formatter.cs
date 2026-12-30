using Socordia.Formatting;

namespace Socordia.Formatting;

public static class Formatter
{
    // Formats the text in stages: whole-line rewrites first (imports, single-line blocks, braces, empty lines), then the
    // token spacing, then indentation and line breaks, and last the alignment of assignments.
    public static string Format(string text, EditorFormattingOptions? formatting = null) =>
        FormatFrom(text, 0, formatting);

    // Formats text that starts inside `startDepth` open blocks, so a selected part of a document keeps its indentation.
    // The token check compares against the text itself, so a selection is only accepted when its tokens are unchanged.
    public static string FormatFrom(string text, int startDepth, EditorFormattingOptions? formatting = null)
    {
        formatting ??= EditorFormattingOptions.Default;

        var lines = text.Split('\n').Select(raw => TrimLine(raw, formatting)).ToList();

        if (formatting.SortImportsOnSave)
            lines = SortImports(lines);

        lines = ApplySingleLineBlocks(lines, formatting);
        lines = PlaceOpenBraces(lines, formatting);
        lines = BreakWhereClauses(lines);
        lines = BreakQueryClauses(lines);
        lines = TidyEmptyLines(lines, formatting);

        var output = Layout(lines, formatting, startDepth);

        if (formatting.AlignAssignments)
            output = AlignAssignments(output);

        var result = string.Join(formatting.NewLine, output);
        if (formatting.InsertFinalNewline && !result.EndsWith(formatting.NewLine, StringComparison.Ordinal))
            result += formatting.NewLine;

        // A formatter may only change whitespace, comments' trailing spaces and the order of imports when sorting is on.
        // Any other change would alter the code, so the original text is kept.
        if (!PreservesTokens(text, result, formatting.SortImportsOnSave))
        {
            Console.Error.WriteLine("Formatting was skipped: the result would change the code.");
            return text;
        }

        return result;
    }

    // True when both texts hold the same tokens in the same order, ignoring spacing, line breaks and trailing whitespace
    // of comments. Import lines are compared in sorted order when the sort option is on, because sorting moves them.
    public static bool PreservesTokens(string before, string after, bool sortImports = false)
    {
        return TokenTexts(before, sortImports).SequenceEqual(TokenTexts(after, sortImports: false));
    }

    private static List<string> TokenTexts(string text, bool sortImports)
    {
        var lines = text.Split('\n').Select(line => line.Trim()).ToList();
        if (sortImports)
            lines = SortImports(lines);

        return lines
            .SelectMany(line => Tokenize(line).Select(token => token.IsComment ? token.Text.TrimEnd(' ', '\t') : token.Text))
            .ToList();
    }

    // Removes the line ending and, when the file asks for it, the trailing whitespace; the indentation is removed always.
    private static string TrimLine(string raw, EditorFormattingOptions formatting)
    {
        var line = formatting.TrimTrailingWhitespace ? raw.TrimEnd('\r', ' ', '\t') : raw.TrimEnd('\r');
        return line.TrimStart();
    }

    // Sorts each run of consecutive import lines alphabetically, ignoring case. Other lines keep their place.
    private static List<string> SortImports(List<string> lines)
    {
        var result = new List<string>(lines.Count);
        var index = 0;

        while (index < lines.Count)
        {
            if (!IsImport(lines[index]))
            {
                result.Add(lines[index++]);
                continue;
            }

            var run = new List<string>();
            while (index < lines.Count && IsImport(lines[index]))
                run.Add(lines[index++]);

            run.Sort(StringComparer.OrdinalIgnoreCase);
            result.AddRange(run);
        }

        return result;
    }

    private static bool IsImport(string line) => FirstWord(line) == "import";

    // Expands a block written on one line into header, body and closing brace, or joins a header, a single body line
    // and a closing brace into one line. Lines with strings or comments are left alone, so braces inside them never count.
    private static List<string> ApplySingleLineBlocks(List<string> lines, EditorFormattingOptions formatting)
    {
        if (formatting.SingleLineBlocks == SingleLineBlockMode.Ignore)
            return lines;

        var result = new List<string>(lines.Count);
        var index = 0;

        while (index < lines.Count)
        {
            var line = lines[index];

            if (formatting.SingleLineBlocks == SingleLineBlockMode.Expand && IsPlainOneLineBlock(line, out var header, out var body))
            {
                result.Add(header + " {");
                result.Add(body);
                result.Add("}");
                index++;
                continue;
            }

            if (formatting.SingleLineBlocks == SingleLineBlockMode.Collapse
                && index + 2 < lines.Count
                && line.EndsWith('{') && !HasQuoteOrComment(line)
                && IsSimpleBodyLine(lines[index + 1]) && lines[index + 2] == "}")
            {
                result.Add(line[..^1].TrimEnd() + " { " + lines[index + 1] + " }");
                index += 3;
                continue;
            }

            result.Add(line);
            index++;
        }

        return result;
    }

    // True for `header { body }` on one line: exactly one brace pair, no strings or comments, a header and a body.
    private static bool IsPlainOneLineBlock(string line, out string header, out string body)
    {
        header = string.Empty;
        body = string.Empty;

        if (HasQuoteOrComment(line) || Opens(line) != 1 || Closes(line) != 1)
            return false;

        var open = line.IndexOf('{');
        var close = line.IndexOf('}');
        if (close < open || !line.TrimEnd().EndsWith('}') || line.StartsWith('}'))
            return false;

        header = line[..open].TrimEnd();
        body = line[(open + 1)..close].Trim();

        return header.Length > 0 && body.Length > 0;
    }

    // A body line that can share a line with its header: a statement ending in `;`, with no braces, quotes or comments.
    private static bool IsSimpleBodyLine(string line) =>
        line.Length > 0 && line.EndsWith(';') && Opens(line) == 0 && Closes(line) == 0 && !HasQuoteOrComment(line);

    private static bool HasQuoteOrComment(string line) => line.Contains('"') || line.Contains('\'') || line.Contains("//");

    // `where` clauses of a declaration always stand on their own lines; Layout indents them one level under the header.
    // A query `return from x in values let y = x * 10 where y > 10 select y + x;` is laid out with the clauses under each
    // other, one step in from the `return` line: `return`, then `from`, `let`, `where` and `select` in one column. Only a
    // query that starts a `return` line is laid out, so other uses of the words are left as they are.
    private static List<string> BreakQueryClauses(List<string> lines)
    {
        var result = new List<string>(lines.Count);

        foreach (var line in lines)
        {
            var fromAt = QueryStart(line);
            if (fromAt < 0 || QuoteOrComment(line))
            {
                result.Add(line);
                continue;
            }

            var lead = LeadingWhitespace(line);
            var starts = QueryClausePositions(line, fromAt);
            var head = line[..starts[0]].Trim();

            // A `return` keeps its own line, and the query goes under it one step in. Otherwise the query starts on the line
            // that holds its head, and the clauses after the first sit one step in from that line.
            var clauseIndent = lead + "    ";
            if (head is "return" or "")
            {
                if (head.Length > 0)
                    result.Add(lead + head);
            }
            else
            {
                result.Add(lead + head + " " + line[starts[0]..(starts.Count > 1 ? starts[1] : line.Length)].Trim());
                starts = starts.Skip(1).ToList();
            }

            for (var index = 0; index < starts.Count; index++)
            {
                var end = index + 1 < starts.Count ? starts[index + 1] : line.Length;
                var clause = line[starts[index]..end].Trim();
                if (clause.Length > 0)
                    result.Add(clauseIndent + clause);
            }
        }

        return result;
    }

    // The position of a query's `from` on the line: a `from <name> in` as a whole word, wherever it stands. Returns -1
    // when the line holds no query.
    private static int QueryStart(string line)
    {
        // `from item at index in items` also names the position of each element, so the optional `at <name>` is allowed.
        var match = System.Text.RegularExpressions.Regex.Match(line, @"(?<![\w])from\s+\w+(\s+at\s+\w+)?\s+in\s");
        return match.Success ? match.Index : -1;
    }

    // The positions of the query clause keywords from `from` on, as whole words outside strings and comments.
    private static List<int> QueryClausePositions(string line, int from)
    {
        var positions = new List<int>();

        for (var index = from; index < line.Length; index++)
        {
            if (index > 0 && IsWordChar(line[index - 1]))
                continue;

            foreach (var keyword in QueryKeywords)
            {
                var after = index + keyword.Length;
                if (after <= line.Length && string.CompareOrdinal(line, index, keyword, 0, keyword.Length) == 0
                    && (after == line.Length || !IsWordChar(line[after])))
                {
                    positions.Add(index);
                    index = after - 1;
                    break;
                }
            }
        }

        return positions;
    }

    // `into` is not a break point: it stays on the line of the `select` it continues.
    private static readonly string[] QueryKeywords = ["from", "let", "join", "where", "distinct", "orderby", "skip", "take", "group", "select", "aggregate", "chunk", "reverse", "collect", "any", "all", "contains"];

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static bool QuoteOrComment(string line) => line.Contains('"') || line.Contains("//");

    private static List<string> BreakWhereClauses(List<string> lines)
    {
        var result = new List<string>(lines.Count);

        foreach (var line in lines)
        {
            var positions = WherePositions(line);

            if (positions.Count == 0)
            {
                result.Add(line);
                continue;
            }

            var prefix = line[..positions[0]].TrimEnd();
            var startsWithWhere = positions[0] == 0;
            var afterHeader = result.Count > 0
                              && (IsWhereClauseLine(result[^1])
                                  || CategoryOf(result[^1].TrimEnd('{', ' ')) is BraceLines.Types or BraceLines.Functions);

            if (!(prefix.Length > 0 && CategoryOf(prefix) is BraceLines.Types or BraceLines.Functions)
                && !(startsWithWhere && afterHeader))
            {
                result.Add(line);
                continue;
            }

            if (prefix.Length > 0)
                result.Add(prefix);

            for (var index = 0; index < positions.Count; index++)
            {
                var end = index + 1 < positions.Count ? positions[index + 1] : line.Length;
                var clause = line[positions[index]..end].TrimEnd();
                if (clause.Length > 0)
                    result.Add(clause);
            }
        }

        return result;
    }

    // The positions of a `where` token outside strings and comments, as a whole word.
    private static List<int> WherePositions(string line)
    {
        var positions = new List<int>();
        var index = 0;

        while (index < line.Length)
        {
            var current = line[index];

            if (current == '"' || current == '\'')
            {
                index = FindClosingQuote(line, index);
                continue;
            }

            if (current == '/' && index + 1 < line.Length && line[index + 1] == '/')
                break;

            if (char.IsLetterOrDigit(current) || current == '_')
            {
                var end = index;
                while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] == '_'))
                    end++;

                if (line[index..end] == "where")
                    positions.Add(index);

                index = end;
                continue;
            }

            index++;
        }

        return positions;
    }

    private static bool IsWhereClauseLine(string line) =>
        FirstWord(line) == "where" && line.Contains(':');

    // A query clause on a line of its own, directly under a `return` line, sits one step in from that line.

    // Moves the opening brace of each block onto the line the setting asks for. A header whose category is listed gets
    // its brace on a line of its own; a lone brace whose header is not listed is joined back onto that header. Other
    // lines are left as they are.
    private static List<string> PlaceOpenBraces(List<string> lines, EditorFormattingOptions formatting)
    {
        var result = new List<string>(lines.Count);

        foreach (var line in lines)
        {
            if (line == "{" && result.Count > 0 && result[^1].Length > 0 && !IsBraceHeader(result[^1], formatting)
                && !EndsBlock(result[^1]))
            {
                result[^1] = result[^1] + " {";
                continue;
            }

            if (line.Length > 1 && line.EndsWith('{') && IsBraceHeader(line[..^1].TrimEnd(), formatting))
            {
                var header = line[..^1].TrimEnd();
                result.Add(header);
                result.Add("{");
                continue;
            }

            result.Add(line);
        }

        return result;
    }

    // Removes empty lines right after a block opens or right before it closes, when the settings ask for it, and caps
    // runs of empty lines at the maximum. Blank lines between top-level declarations are added in Layout.
    private static List<string> TidyEmptyLines(List<string> lines, EditorFormattingOptions formatting)
    {
        var result = new List<string>(lines.Count);

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];

            if (line.Length == 0)
            {
                if (formatting.BlankLineAfterBlockHeader && result.Count > 0 && result[^1].EndsWith('{'))
                    continue;

                if (formatting.BlankLineAfterBlockHeader && index + 1 < lines.Count && lines[index + 1].StartsWith('}'))
                    continue;

                if (formatting.MaxEmptyLines is { } max && result.Count > 0 && result[^1].Length == 0
                    && TrailingEmptyLines(result) >= max)
                    continue;
            }

            result.Add(line);
        }

        return result;
    }

    private static int TrailingEmptyLines(List<string> lines)
    {
        var count = 0;
        for (var index = lines.Count - 1; index >= 0 && lines[index].Length == 0; index--)
            count++;

        return count;
    }

    // True when the header's block takes its brace on a line of its own under the setting.
    private static bool IsBraceHeader(string header, EditorFormattingOptions formatting)
    {
        var category = CategoryOf(header);
        return category is not null && formatting.NewLineBeforeOpenBrace.HasFlag(category.Value);
    }

    // The kind of block a header opens. A line that is not a declaration or a statement header has no category.
    private static BraceLines? CategoryOf(string header)
    {
        if (header.Length == 0 || header.EndsWith(';') || header.EndsWith('}'))
            return null;

        var words = header.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

        if (words.Contains("func", StringComparer.Ordinal) || words.Contains("macro", StringComparer.Ordinal))
            return BraceLines.Functions;

        if (words.Any(word => DeclarationKeywords.Contains(word, StringComparer.Ordinal)))
            return BraceLines.Types;

        if (words.Length > 0 && ControlKeywords.Contains(words[0], StringComparer.Ordinal) && IsLanguageKeyword(words[0]))
            return BraceLines.ControlBlocks;

        return null;
    }

    // The words the language reads as control flow and as type declarations. They come from the language's own keyword
    // table, so a word the compiler does not know is never treated as one here.
    private static readonly string[] ControlKeywords = ["if", "else", "for", "while", "match", "try", "catch", "switch"];

    private static readonly string[] DeclarationKeywords =
    [
        "class", "struct", "interface", "enum", "union", "mixin", "bitfield", "type", "unit", "unit_group",
        "delegate", "implement"
    ];

    // True when the word is a keyword of the language, as the compiler's lexer reads it.
    private static bool IsLanguageKeyword(string word) =>
        Socordia.CodeAnalysis.Parsing.TokenUtils.GetTokenType(word) != Socordia.CodeAnalysis.Parsing.TokenType.Identifier;

    // A line that closes a block cannot be the header of a new one, so a brace after it is not joined to it.
    private static bool EndsBlock(string line) => line.EndsWith('}');

    // Lays the lines out: indentation by brace depth, `case` labels, blank lines between top-level declarations, the
    // token spacing, and line breaks for lines that are too long.
    private static List<string> Layout(List<string> lines, EditorFormattingOptions formatting, int startDepth)
    {
        var output = new List<string>();
        var depth = startDepth;
        var blocks = new List<bool>();
        var caseOpen = false;

        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                output.Add(string.Empty);
                continue;
            }

            var closes = Closes(line);
            for (var index = 0; index < closes && blocks.Count > 0; index++)
                blocks.RemoveAt(blocks.Count - 1);

            depth = Math.Max(depth - closes, 0);
            if (closes > 0)
                caseOpen = false;

            if (formatting.BlankLineBetweenDeclarations && depth == 0 && IsTopLevelDeclaration(line)
                && output.Count > 0 && output[^1].Length > 0)
                output.Add(string.Empty);

            var tokens = Tokenize(line);
            var trailing = line.Length - line.TrimEnd(' ', '\t').Length;
            ApplySpacing(tokens, line, formatting);

            // Inside a match, the case labels sit one level in from the match and their bodies stay under them. With the
            // setting off, a case label sits at the level of the match body.
            // Inside a match, a case label and the body under it can be indented one level deeper, if the setting asks for it.
            var inMatch = blocks.Count > 0 && blocks[^1];
            var indentLevel = depth;
            if (IsWhereClauseLine(line))
                indentLevel = depth + 1;
            else if (inMatch && IsCaseLabel(line))
                indentLevel = formatting.IndentCaseLabels ? depth : Math.Max(depth - 1, 0);
            else if (inMatch && formatting.IndentCaseLabels && caseOpen)
                indentLevel = depth + 1;

            if (inMatch && IsCaseLabel(line))
                caseOpen = true;

            var indent = string.Concat(Enumerable.Repeat(formatting.IndentUnit, indentLevel));
            tokens = SpaceBraceOfDeclaration(tokens);

            var wrapped = new List<string>();
            var steps = formatting.PipeStyle == PipeStyle.Multiline ? SplitPipeSteps(tokens) : [tokens];
            for (var step = 0; step < steps.Count; step++)
            {
                // The first step keeps the line's indentation; the steps after it sit one level deeper, under the value.
                var stepIndent = step == 0 ? indent : indent + formatting.IndentUnit;
                wrapped.AddRange(Wrap(steps[step], stepIndent, formatting));
            }

            if (trailing > 0 && wrapped.Count > 0)
                wrapped[^1] += line[^trailing..];

            output.AddRange(wrapped);

            var opens = Opens(line);
            for (var index = 0; index < opens; index++)
                blocks.Add(FirstWord(line) == "match");

            depth += opens;
        }

        return output;
    }

    private static bool IsCaseLabel(string line) => FirstWord(line) is "case" or "default";

    // A line that declares a type or a function at the top level, which gets a blank line before it.
    private static bool IsTopLevelDeclaration(string line) => CategoryOf(line.TrimEnd('{', ' ')) is BraceLines.Types or BraceLines.Functions;

    private static string FirstWord(string line)
    {
        var end = 0;
        while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] == '_'))
            end++;

        return line[..end];
    }

    private static int Opens(string line) => line.Count(c => c == '{');

    private static int Closes(string line) => line.Count(c => c == '}');

    // Puts a line's tokens back together and breaks it after a comma inside parentheses when it is longer than the limit.
    // The continuation is indented one level deeper. Lines with comments are never broken.
    private static IEnumerable<string> Wrap(List<Token> tokens, string indent, EditorFormattingOptions formatting)
    {
        var text = Render(tokens);
        var limit = formatting.MaxLineLength;

        if (limit is not { } max || indent.Length + text.Length <= max || tokens.Any(token => token.IsComment))
        {
            yield return indent + text;
            yield break;
        }

        var start = 0;
        var currentIndent = indent;
        var pieces = new List<string>();

        while (currentIndent.Length + RenderFrom(tokens, start).Length > max)
        {
            var breakAt = BreakPoint(tokens, start, currentIndent.Length, max);
            if (breakAt < 0)
                break;

            pieces.Add(currentIndent + RenderRange(tokens, start, breakAt));
            start = breakAt;
            currentIndent = indent + formatting.IndentUnit;
        }

        pieces.Add(currentIndent + RenderFrom(tokens, start));
        foreach (var piece in pieces)
            yield return piece;
    }

    // Splits a line at each `|>` that is not inside brackets. Every step after the first starts with its `|>`, so the
    // chain reads `value`, then `|> f()`, then `|> g()`, one step per line. A line without such a `|>` is one step.
    private static List<List<Token>> SplitPipeSteps(List<Token> tokens)
    {
        var steps = new List<List<Token>>();
        var current = new List<Token>();
        var depth = 0;

        foreach (var token in tokens)
        {
            if (token.Text is "(" or "[" or "{")
                depth++;
            else if (token.Text is ")" or "]" or "}")
                depth = Math.Max(depth - 1, 0);

            if (token.Text == "|>" && depth == 0 && current.Count > 0)
            {
                steps.Add(current);
                current = [];
            }

            current.Add(token);
        }

        steps.Add(current);
        return steps;
    }

    // The index of the token after the last comma, inside parentheses, that still fits the limit. -1 when there is none.
    private static int BreakPoint(List<Token> tokens, int start, int indentWidth, int max)
    {
        var width = indentWidth;
        var depth = 0;
        var best = -1;

        for (var index = start; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var gap = index == start ? 0 : token.Lead.Length;

            width += gap + token.Text.Length;
            if (width > max)
                break;

            if (token.Text == "(")
                depth++;
            else if (token.Text == ")")
                depth = Math.Max(depth - 1, 0);
            else if (token.Text == "," && depth > 0 && index + 1 < tokens.Count)
                best = index + 1;
        }

        return best;
    }

    // Aligns the `=` of consecutive `let` lines at the same indentation, so their values start in one column.
    private static List<string> AlignAssignments(List<string> lines)
    {
        var result = new List<string>(lines);
        var index = 0;

        while (index < result.Count)
        {
            if (!IsLetAssignment(result[index]))
            {
                index++;
                continue;
            }

            var start = index;
            var indent = LeadingWhitespace(result[index]);

            while (index < result.Count && IsLetAssignment(result[index]) && LeadingWhitespace(result[index]) == indent)
                index++;

            var names = result.Skip(start).Take(index - start)
                .Select(line => line[..line.IndexOf(" = ", StringComparison.Ordinal)].TrimEnd())
                .ToList();
            var width = names.Max(name => name.Length);

            for (var line = start; line < index; line++)
            {
                var split = result[line].IndexOf(" = ", StringComparison.Ordinal);
                result[line] = names[line - start].PadRight(width) + result[line][split..];
            }
        }

        return result;
    }

    private static bool IsLetAssignment(string line) =>
        FirstWord(line.TrimStart()) == "let" && line.Contains(" = ", StringComparison.Ordinal) && !HasQuoteOrComment(line);

    private static string LeadingWhitespace(string line) => line[..(line.Length - line.TrimStart().Length)];

    // ----- Token spacing -----------------------------------------------------------------------------------------

    private sealed class Token(string text, string lead, bool isComment = false)
    {
        public string Text { get; } = text;
        public string Lead { get; set; } = lead;
        public bool IsComment { get; } = isComment;
        public bool IsString { get; init; }
    }

    private static readonly HashSet<string> TwoCharOperators = new(StringComparer.Ordinal)
    {
        "==", "!=", "<=", ">=", "&&", "||", "+=", "-=", "*=", "/=", "->", "=>", "..", "::", "|>", "**", "<<", ">>"
    };

    // `>>` is not a binary operator here: it also closes a generic type such as `List<List<i32>>`, and that spacing stays.
    private static readonly HashSet<string> BinaryOperators = new(StringComparer.Ordinal)
    {
        "==", "!=", "<=", ">=", "&&", "||", "+=", "-=", "*=", "/=", "+", "-", "*", "/", "%", "=", "=>", "|>", "**", "<<",
        "and", "or", "is"
    };

    // Words after which a sign or an opening bracket starts an operand, so the sign is unary.
    private static readonly HashSet<string> ExpressionKeywords = new(StringComparer.Ordinal)
    {
        "return", "if", "while", "match", "case", "let", "else", "for", "in"
    };

    private static List<Token> Tokenize(string line)
    {
        var tokens = new List<Token>();
        var index = 0;
        var lead = string.Empty;

        while (index < line.Length)
        {
            var current = line[index];

            if (current is ' ' or '\t')
            {
                lead += current;
                index++;
                continue;
            }

            int end;
            var isComment = false;
            var isString = false;

            if (current == '"' || current == '\'')
            {
                end = FindClosingQuote(line, index);
                isString = true;
            }
            else if (current == '/' && index + 1 < line.Length && line[index + 1] == '/')
            {
                end = line.Length;
                isComment = true;
            }
            else if (char.IsLetterOrDigit(current) || current == '_')
            {
                end = index;
                while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] == '_'))
                    end++;
            }
            else if (index + 1 < line.Length && TwoCharOperators.Contains(line.Substring(index, 2)))
            {
                end = index + 2;
            }
            else
            {
                end = index + 1;
            }

            tokens.Add(new Token(line[index..end], lead, isComment) { IsString = isString });
            lead = string.Empty;
            index = end;
        }

        return tokens;
    }

    // A declaration opens its body after exactly one space, so `class Point{` becomes `class Point {`, and a statement
    // such as `if (x) {` keeps the spacing it was written with. The space is set on the `{` token itself.
    private static List<Token> SpaceBraceOfDeclaration(List<Token> tokens)
    {
        if (tokens.Count < 2 || tokens[^1].Text != "{" || tokens[^1].IsComment)
            return tokens;

        var header = string.Concat(tokens.Take(tokens.Count - 1).Select(token => token.Lead + token.Text)).TrimEnd();
        if (CategoryOf(header) is BraceLines.Types or BraceLines.Functions || IsWhereClauseLine(header))
            tokens[^1].Lead = " ";

        return tokens;
    }

    // The index just after a string or char literal that starts at `start`. An unterminated literal runs to the end.
    private static int FindClosingQuote(string line, int start)
    {
        var quote = line[start];
        var index = start + 1;

        while (index < line.Length)
        {
            if (line[index] == '\\')
                index += 2;
            else if (line[index] == quote)
                return index + 1;
            else
                index++;
        }

        return line.Length;
    }

    // Trailing whitespace from the source is not a token, so it is only rendered when it is kept.
    private static string Render(List<Token> tokens) => RenderFrom(tokens, 0);

    private static string RenderFrom(List<Token> tokens, int start) => RenderRange(tokens, start, tokens.Count);

    private static string RenderRange(List<Token> tokens, int start, int end)
    {
        var text = new System.Text.StringBuilder();
        for (var index = start; index < end; index++)
        {
            if (index > start)
                text.Append(tokens[index].Lead);
            text.Append(tokens[index].Text);
        }

        return text.ToString();
    }

    // Applies the spacing rules to the tokens of one line. Each rule sets the space in front of a token; strings and
    // comments are never split, so their contents are kept.
    private static void ApplySpacing(List<Token> tokens, string line, EditorFormattingOptions formatting)
    {
        if (formatting.SpaceAroundOperators)
            SpaceBinaryOperators(tokens);

        SetSpacingAfter(tokens, formatting.SpaceAfterComma, t => t.Text == ",", next => next is not (")" or "]" or "}"));

        if (formatting.SpaceInsideParens != SpacingMode.Ignore)
            SpaceInsideParens(tokens, formatting.SpaceInsideParens);

        if (formatting.SpaceAfterKeyword != SpacingMode.Ignore && !IsDeclarationLine(line))
            SetSpacingAfter(tokens, formatting.SpaceAfterKeyword, t => ControlKeywords.Contains(t.Text, StringComparer.Ordinal),
                next => next == "(");

        if (formatting.SpaceBeforeCallParen != SpacingMode.Ignore && !IsDeclarationLine(line))
            SpaceBeforeCallParen(tokens, formatting.SpaceBeforeCallParen);

        if (formatting.SpaceAroundColon != SpacingMode.Ignore && !IsCaseLabel(line))
            SpaceAroundColon(tokens, formatting.SpaceAroundColon);

        if (formatting.CollapseSpaces)
            CollapseLeads(tokens);
    }

    // A line with a declaration keyword or `func`/`macro` keeps its own spacing before a call paren.
    private static bool IsDeclarationLine(string line) =>
        CategoryOf(line.TrimEnd('{', ' ')) is BraceLines.Types or BraceLines.Functions;

    // Puts one space on each side of a binary operator. A `+` or `-` that starts an operand (a sign) keeps its spacing.
    private static void SpaceBinaryOperators(List<Token> tokens)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (token.IsComment || token.IsString || !BinaryOperators.Contains(token.Text))
                continue;

            if (token.Text is "+" or "-" && IsUnary(tokens, index))
                continue;

            token.Lead = " ";
            if (index + 1 < tokens.Count && (token.Text == "=>" || tokens[index + 1].Text is not (")" or "]" or "}" or ";" or "," or "{")))
                tokens[index + 1].Lead = " ";
        }
    }

    // A sign is unary when the token before it cannot end an operand: at the start, after an opening bracket, a comma,
    // another operator, or a keyword that starts an expression.
    private static bool IsUnary(List<Token> tokens, int index)
    {
        if (index == 0)
            return true;

        var previous = tokens[index - 1];
        if (previous.IsComment)
            return true;

        return previous.Text is "(" or "[" or "{" or "," or ";" or "=" or "+=" or "-=" or "*=" or "/=" or "+" or "-"
            or "*" or "/" or "%" or "**" or "<<" or ">>" or "==" or "!=" or "<=" or ">=" or "&&" or "||" or "and" or "or" or "is" or "=>" or "<" or ">"
            || ExpressionKeywords.Contains(previous.Text);
    }

    private static void SetSpacingAfter(List<Token> tokens, SpacingMode mode, Func<Token, bool> trigger, Func<string, bool> applies)
    {
        if (mode == SpacingMode.Ignore)
            return;

        for (var index = 0; index + 1 < tokens.Count; index++)
        {
            if (tokens[index].IsComment || !trigger(tokens[index]))
                continue;

            var next = tokens[index + 1];
            if (next.IsComment || !applies(next.Text))
                continue;

            next.Lead = mode == SpacingMode.Insert ? " " : string.Empty;
        }
    }

    // Inserts a space just inside each round bracket, or removes it. An empty pair `()` is left alone.
    private static void SpaceInsideParens(List<Token> tokens, SpacingMode mode)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (token.IsComment || token.Text != "(" || index + 1 >= tokens.Count)
                continue;

            var next = tokens[index + 1];
            if (next.Text == ")" || next.IsComment)
                continue;

            next.Lead = mode == SpacingMode.Insert ? " " : string.Empty;

            if (index + 2 < tokens.Count && tokens[index + 2].Text == ")" && mode == SpacingMode.Insert)
            {
                tokens[index + 2].Lead = " ";
            }
            else if (index + 2 < tokens.Count && tokens[index + 2].Text == ")")
            {
                tokens[index + 2].Lead = string.Empty;
            }
        }
    }

    // Spaces a word that is not a keyword from the `(` that follows it, when the setting asks for it.
    private static void SpaceBeforeCallParen(List<Token> tokens, SpacingMode mode)
    {
        for (var index = 0; index + 1 < tokens.Count; index++)
        {
            var word = tokens[index];
            var paren = tokens[index + 1];

            if (word.IsComment || word.IsString || paren.Text != "(" || (!char.IsLetterOrDigit(word.Text[0]) && word.Text[0] != '_'))
                continue;

            if (ControlKeywords.Contains(word.Text, StringComparer.Ordinal) || DeclarationKeywords.Contains(word.Text, StringComparer.Ordinal))
                continue;

            paren.Lead = mode == SpacingMode.Insert ? " " : string.Empty;
        }
    }

    // Puts a space after the colon of a type annotation and before it, or removes both. `::` is not a colon here.
    private static void SpaceAroundColon(List<Token> tokens, SpacingMode mode)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (token.IsComment || token.Text != ":")
                continue;

            token.Lead = mode == SpacingMode.Insert ? " " : string.Empty;

            if (index + 1 < tokens.Count && !tokens[index + 1].IsComment)
                tokens[index + 1].Lead = mode == SpacingMode.Insert ? " " : string.Empty;
        }
    }

    // Reduces every run of spaces and tabs between two tokens to one space. The leading whitespace of the line is kept.
    private static void CollapseLeads(List<Token> tokens)
    {
        for (var index = 1; index < tokens.Count; index++)
        {
            if (!tokens[index].IsComment && tokens[index].Lead.Length > 0)
                tokens[index].Lead = " ";
        }
    }
}