using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements.Loops;

// continue; repeats the innermost loop, continue name; repeats the loop with that label.
public sealed class ContinueStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;
        var label = iterator.ConsumeIfMatch(TokenType.Identifier) ? iterator.Prev.Text : null;
        iterator.Match(TokenType.Semicolon);

        return new ContinueStatement { Label = label };
    }
}