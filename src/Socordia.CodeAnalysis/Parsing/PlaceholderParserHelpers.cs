using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

namespace Socordia.CodeAnalysis.Parsing;

// Skips compile-time mixin constructs (`$if`, `$let`, `$init`, `$factory`, loops) while keeping their source span, so
// the expander can read the construct back from the document text. The parser only has to keep the surrounding
// declaration parseable.
internal static class PlaceholderParserHelpers
{
    // True for the keyword after `$` that starts a compile-time construct.
    public static bool IsLogicKeyword(Token token) =>
        token.Text is "if" or "when" or "else" or "let" or "const" or "init" or "factory";

    // Consumes the token after `$` and the rest of the construct. The caller consumed the `$`.
    public static EmptyNode Parse(TokenIterator iterator, Parser parser, bool members = false)
    {
        var start = iterator.Prev;
        var name = iterator.Current.Text;
        iterator.NextToken();

        switch (name)
        {
            case "if":
            case "when":
                if (TryParseCondition(iterator, parser, members) is { } condition)
                {
                    parser.RecordSpan(condition, start);
                    return condition;
                }

                SkipConditionAndBlock(iterator);
                SkipElseChain(iterator);
                break;
            case "else":
                if (iterator.IsMatch(TokenType.If))
                    iterator.NextToken();
                SkipConditionAndBlock(iterator);
                SkipElseChain(iterator);
                break;
            case "let":
            case "const":
                SkipToSemicolon(iterator);
                break;
            case "init":
            case "factory":
                SkipConditionAndBlock(iterator);
                break;
            case "splice":
                if (TryParseSplice(iterator) is { } splice)
                {
                    parser.RecordSpan(splice, start);
                    return splice;
                }

                parser.SkipPlaceholderArguments();
                break;
            case "rule":
                if (TryParseRule(iterator, parser) is { } rule)
                {
                    parser.RecordSpan(rule, start);
                    return rule;
                }

                parser.SkipPlaceholderArguments();
                break;
            default:
                if (name is "fields" or "properties" or "methods" or "parameters" or "constructors" or "indexers"
                    or "attributes" or "constants")
                {
                    SkipConditionAndBlock(iterator);
                }
                else
                {
                    parser.SkipPlaceholderArguments();
                }

                break;
        }

        var node = new SkippedPlaceholder();
        parser.RecordSpan(node, start);
        return node;
    }

    // Reads `$rule(side, Type, …) { … }`: the name after `$` has been consumed, so the iterator stands at `(`. The
    // header is read from the document text, and the body is the text between its braces. Nothing is consumed when
    // the header has no side and no type, so the caller can skip it as before.
    private static MixinRule? TryParseRule(TokenIterator iterator, Parser parser)
    {
        if (!iterator.IsMatch(TokenType.OpenParen))
            return null;

        var open = iterator.Current;
        var close = iterator.Current;
        var probe = 0;
        var depth = 0;

        // Find the parenthesis that closes the header, skipping strings and nested parentheses.
        while (iterator.Peek(probe).Type is not TokenType.EOF)
        {
            var token = iterator.Peek(probe);

            if (token.Type == TokenType.OpenParen)
                depth++;
            else if (token.Type == TokenType.CloseParen && --depth == 0)
            {
                close = token;
                break;
            }

            probe++;
        }

        if (close.Type != TokenType.CloseParen)
            return null;

        var header = parser.Document.Text.Substring(open.End, close.Start - open.End);
        var arguments = MixinSourceText.SplitArguments(header);

        if (arguments.Count < 2)
            return null;

        // The body starts at the next brace after the header and runs to its matching brace.
        var afterClose = iterator.Peek(probe + 1);

        if (afterClose.Type != TokenType.OpenCurly)
            return null;

        var bodyOpen = afterClose;
        var end = MixinSourceText.MatchingBrace(parser.Document.Text, bodyOpen.Start);

        if (end < 0)
            return null;

        var code = parser.Document.Text.Substring(bodyOpen.Start + 1, end - bodyOpen.Start - 1);

        // Consume the header, the body and the closing brace, so the member loop continues after the rule.
        while (iterator.Current.Start <= end && !iterator.IsMatch(TokenType.EOF))
            iterator.NextToken();

        return new MixinRule(arguments[0], [.. arguments.Skip(1)], code);
    }

    // Reads `$splice($name)` or `$splice(name)`: the name after `$` has been consumed, so the iterator stands at `(`.
    // Nothing is consumed and no message is added when the arguments are no splice, so the caller can skip them.
    public static QuoteSplice? TryParseSplice(TokenIterator iterator)
    {
        if (!iterator.IsMatch(TokenType.OpenParen))
            return null;

        var position = iterator.Position;
        iterator.NextToken();

        if (iterator.IsMatch(TokenType.Dollar))
            iterator.NextToken();

        if (!iterator.IsMatch(TokenType.Identifier) || iterator.Peek(1).Type != TokenType.CloseParen)
        {
            iterator.Position = position;
            return null;
        }

        var name = iterator.Current.Text;
        iterator.NextToken();
        iterator.NextToken();

        return new QuoteSplice(name);
    }

    // Reads `$if condition { … } $else { … }`. The branches hold members where the condition stands among members and
    // statements elsewhere; the condition is the text up to the opening brace. Nothing is kept when a branch does not
    // parse, or when the `$else` is a chain of conditions, so the caller skips the construct as it always did.
    private static MixinCondition? TryParseCondition(TokenIterator iterator, Parser parser, bool members)
    {
        var position = iterator.Position;
        var messages = iterator.Messages.Count;
        var parserMessages = parser.Messages.Count;
        var first = iterator.Current;

        while (!iterator.IsMatch(TokenType.OpenCurly) && !iterator.IsMatch(TokenType.EOF))
            iterator.NextToken();

        if (iterator.Position == position || !iterator.IsMatch(TokenType.OpenCurly))
            return Rollback(iterator, parser, position, messages, parserMessages);

        var condition = parser.Document.Text.Substring(first.Start, iterator.Current.Start - first.Start).ToString()
            .Trim();
        var then = ParseBranch(iterator, parser, members);

        if (then is null)
            return Rollback(iterator, parser, position, messages, parserMessages);

        Block? otherwise = null;

        if (iterator.IsMatch(TokenType.Dollar) && iterator.Peek(1).Text == "else")
        {
            iterator.NextToken();
            iterator.NextToken();
            otherwise = ParseBranch(iterator, parser, members);

            if (otherwise is null)
                return Rollback(iterator, parser, position, messages, parserMessages);
        }

        return new MixinCondition(condition, then, otherwise);
    }

    // Reads `{ … }` as a block. Null when the braces are not there or an item does not parse.
    private static Block? ParseBranch(TokenIterator iterator, Parser parser, bool members)
    {
        if (!iterator.IsMatch(TokenType.OpenCurly))
            return null;

        var messages = iterator.Messages.Count;
        var parserMessages = parser.Messages.Count;
        var items = new List<AstNode>();

        iterator.NextToken();

        while (!iterator.IsMatch(TokenType.CloseCurly) && !iterator.IsMatch(TokenType.EOF)
               && iterator.Messages.Count == messages && parser.Messages.Count == parserMessages)
        {
            items.Add(members ? TypeMemberParser.Parse(iterator, parser) : parser.InvokeStatementParsePoint());
        }

        if (iterator.Messages.Count != messages || parser.Messages.Count != parserMessages
                                                || !iterator.IsMatch(TokenType.CloseCurly))
            return null;

        iterator.NextToken();

        return new Block(items);
    }

    // Puts the position and the messages back as they were, so the skip path reads the construct from the start.
    private static MixinCondition? Rollback(TokenIterator iterator, Parser parser, int position, int messages,
        int parserMessages)
    {
        iterator.Position = position;
        iterator.Messages.RemoveRange(messages, iterator.Messages.Count - messages);
        parser.Messages.RemoveRange(parserMessages, parser.Messages.Count - parserMessages);

        return null;
    }

    private static void SkipElseChain(TokenIterator iterator)
    {
        while (iterator.IsMatch(TokenType.Dollar) && iterator.Peek(1).Text == "else")
        {
            iterator.NextToken();
            iterator.NextToken();

            if (iterator.IsMatch(TokenType.If) || (iterator.IsMatch(TokenType.Identifier) && iterator.Current.Text == "when"))
                iterator.NextToken();

            SkipConditionAndBlock(iterator);
        }
    }

    private static void SkipConditionAndBlock(TokenIterator iterator)
    {
        while (!iterator.IsMatch(TokenType.OpenCurly) && !iterator.IsMatch(TokenType.EOF)
               && !iterator.IsMatch(TokenType.Semicolon))
            iterator.NextToken();

        if (iterator.IsMatch(TokenType.OpenCurly))
            SkipBalancedBlock(iterator);
    }

    private static void SkipToSemicolon(TokenIterator iterator)
    {
        var depth = 0;

        while (!iterator.IsMatch(TokenType.EOF))
        {
            if (iterator.IsMatch(TokenType.OpenParen, TokenType.OpenSquare, TokenType.OpenCurly))
                depth++;
            else if (iterator.IsMatch(TokenType.CloseParen, TokenType.CloseSquare, TokenType.CloseCurly))
                depth = Math.Max(0, depth - 1);
            else if (iterator.IsMatch(TokenType.Semicolon) && depth == 0)
            {
                iterator.NextToken();
                return;
            }

            iterator.NextToken();
        }
    }

    public static void SkipBalancedBlock(TokenIterator iterator)
    {
        if (!iterator.IsMatch(TokenType.OpenCurly))
            return;

        var depth = 0;

        do
        {
            if (iterator.IsMatch(TokenType.OpenCurly))
                depth++;
            else if (iterator.IsMatch(TokenType.CloseCurly))
                depth--;

            iterator.NextToken();
        }
        while (depth > 0 && !iterator.IsMatch(TokenType.EOF));
    }
}
