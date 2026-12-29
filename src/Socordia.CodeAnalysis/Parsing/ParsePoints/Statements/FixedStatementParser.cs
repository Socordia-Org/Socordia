using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

// `fixed let p = numbers { ... }`: the `let` is required, and the block follows the array expression with no semicolon.
public sealed class FixedStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Let);

        var nameToken = ParsingHelpers.Name(iterator);

        iterator.Match(TokenType.EqualsToken);

        var array = Expression.Parse(parser);

        var body = Statement.ParseBlock(parser);

        return new FixedStatement(nameToken.Text, array, body);
    }
}
