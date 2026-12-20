using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements.Loops;

public sealed class ForStatement : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        //for x : i32 in 1..12
        //for x in arr
        //for await x in sequence
        var keywordToken = iterator.Prev;
        var awaitFor = iterator.Current.Type == TokenType.Await;

        if (awaitFor)
            iterator.NextToken();

        var varExpr = Expression.Parse(parser);

        AstNode type = new EmptyNode();

        if (iterator.Current.Type == TokenType.Colon)
        {
            iterator.NextToken();

            type = TypeNameParser.Parse(parser);
        }

        iterator.Match(TokenType.In);

        var collExpr = Expression.Parse(parser);
        var body = Statement.ParseOneOrBlock(parser);

        var loop = SyntaxTree.For(varExpr, type, collExpr, body);

        if (awaitFor && loop is Socordia.CodeAnalysis.AST.Statements.Loops.ForStatement forLoop)
            forLoop.IsAwait = true;

        return loop;
    }
}