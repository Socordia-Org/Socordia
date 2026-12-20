using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

public sealed class YieldStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        if (iterator.ConsumeIfMatch(TokenType.Return))
        {
            if (iterator.ConsumeIfMatch(TokenType.Semicolon))
            {
                return new YieldStatement(new EmptyNode());
            }

            AstNode node = new YieldStatement(Expression.Parse(parser) ?? new EmptyNode());
            iterator.Match(TokenType.Semicolon);

            return node;
        }

        if (iterator.ConsumeIfMatch(TokenType.Break))
        {
            iterator.Match(TokenType.Semicolon);
            return new YieldStatement(new EmptyNode(), isBreak: true);
        }

        parser.AddError("Expected 'return' or 'break' after 'yield'");
        iterator.NextToken();

        return new YieldStatement(new EmptyNode());
    }
}
