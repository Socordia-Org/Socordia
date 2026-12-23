using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

public sealed class ExpressionStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var expr = Expression.Parse(parser);

        // A macro call with a block argument and match_node end at their closing brace, so no semicolon is needed.
        if (expr is MacroCallExpression { BlockSource: not null } || expr is MatchNodeExpression)
        {
            iterator.ConsumeIfMatch(TokenType.Semicolon);
            return expr;
        }

        iterator.Match(TokenType.Semicolon);

        return expr;
    }
}