using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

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
    public static EmptyNode Parse(TokenIterator iterator, Parser parser)
    {
        var start = iterator.Prev;
        var name = iterator.Current.Text;
        iterator.NextToken();

        switch (name)
        {
            case "if":
            case "when":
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

        var node = new EmptyNode();
        parser.RecordSpan(node, start);
        return node;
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
