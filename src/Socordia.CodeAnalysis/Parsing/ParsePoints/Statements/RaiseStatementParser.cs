using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

// `raise Changed(value);`: the call that raises an event, read as an expression and followed by a semicolon.
public sealed class RaiseStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var expression = Expression.Parse(parser) ?? new EmptyNode();
        iterator.Match(TokenType.Semicolon);

        return new RaiseStatement(expression);
    }
}
