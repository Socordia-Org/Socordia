using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements.Loops;

// break; leaves the innermost loop, break name; leaves the loop with that label.
public sealed class BreakStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;
        var label = iterator.ConsumeIfMatch(TokenType.Identifier) ? iterator.Prev.Text : null;
        iterator.Match(TokenType.Semicolon);

        return new BreakStatement { Label = label };
    }
}