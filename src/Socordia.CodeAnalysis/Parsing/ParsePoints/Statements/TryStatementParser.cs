using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

public sealed class TryStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;
        var body = Statement.ParseOneOrBlock(parser);
        List<CatchStatement> catches = [];

        while (iterator.Current.Type == TokenType.Catch)
        {
            var catchToken = iterator.Current;
            iterator.NextToken();

            catches.Add(ParseCatch(parser, catchToken));
        }

        var finallly = new Block([]);
        if (iterator.IsMatch(TokenType.Finally))
        {
            iterator.Match(TokenType.Finally);
            finallly = Statement.ParseOneOrBlock(parser);
        }

        return SyntaxTree.Try(body, catches, finallly);
    }

    private static CatchStatement ParseCatch(Parser parser, Token catchToken)
    {
        var iterator = parser.Iterator;
        iterator.Match(TokenType.OpenParen);
        var exceptionValueName = new Identifier(iterator.Match(TokenType.Identifier).Text);
        iterator.Match(TokenType.Colon);
        var exceptionType = new Identifier(iterator.Match(TokenType.Identifier).Text);
        iterator.Match(TokenType.CloseParen);

        AstNode? filter = null;
        if (iterator.IsMatch(TokenType.When))
        {
            var whenToken = iterator.Current;
            iterator.NextToken();
            filter = ParseFilter(parser, whenToken);
        }

        var body = Statement.ParseOneOrBlock(parser);
        var catchStatement = new CatchStatement(exceptionType, exceptionValueName, body, filter);
        catchStatement.Span = (catchToken.Start, iterator.Prev.End);

        return catchStatement;
    }

    private static AstNode? ParseFilter(Parser parser, Token whenToken)
    {
        var iterator = parser.Iterator;
        var whenPosition = parser.Document.SafePosition(whenToken.Start, whenToken.Text.Length, whenToken.Line - 1,
            whenToken.Column - 1);

        if (!iterator.IsMatch(TokenType.OpenParen))
        {
            parser.AddError("Expected '(' after 'when'", whenPosition);
            SkipToBody(iterator);
            return null;
        }

        iterator.NextToken();

        if (iterator.IsMatch(TokenType.CloseParen) || iterator.IsMatch(TokenType.OpenCurly) || iterator.AtEnd)
        {
            parser.AddError("Expected a filter expression after 'when'", whenPosition);
            if (iterator.IsMatch(TokenType.CloseParen))
            {
                iterator.NextToken();
            }

            return null;
        }

        var expression = Expression.ParseOrNull(parser);
        if (expression is null)
        {
            parser.AddError("Expected a filter expression after 'when'", whenPosition);
            SkipToBody(iterator);
            return null;
        }

        if (iterator.IsMatch(TokenType.CloseParen))
        {
            iterator.NextToken();
            return expression;
        }

        parser.AddError("Expected ')' after the filter expression", whenPosition);
        SkipToBody(iterator);

        return expression;
    }

    private static void SkipToBody(TokenIterator iterator)
    {
        while (!iterator.AtEnd && !iterator.IsMatch(TokenType.OpenCurly) && !iterator.IsMatch(TokenType.CloseCurly))
        {
            iterator.NextToken();
        }
    }
}