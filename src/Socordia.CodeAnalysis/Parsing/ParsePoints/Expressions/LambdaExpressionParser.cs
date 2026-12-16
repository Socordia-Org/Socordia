using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;

// `(a: i32) => a + 1` and `static (a: i32) => a + 1`. A `(` starts a lambda only when the matching `)` is followed by
// `=>`; otherwise it is a group or a tuple.
public sealed class LambdaExpressionParser : IParsePoint
{
    public static bool IsLambdaStart(TokenIterator iterator)
    {
        if (!iterator.IsMatch(TokenType.OpenParen))
            return false;

        var depth = 0;
        for (var i = 0; ; i++)
        {
            var type = iterator.Peek(i).Type;
            if (type == TokenType.EOF)
                return false;

            if (type == TokenType.OpenParen)
                depth++;
            else if (type == TokenType.CloseParen && --depth == 0)
                return iterator.Peek(i + 1).Type == TokenType.GoesTo;
        }
    }

    // Called with the `(` of the parameter list as the current token.
    public static AstNode Parse(TokenIterator iterator, Parser parser, bool isStatic)
    {
        iterator.Match(TokenType.OpenParen);

        var parameters = new List<ParameterDeclaration>();
        if (!iterator.IsMatch(TokenType.CloseParen))
        {
            do
            {
                parameters.Add((ParameterDeclaration)ParameterDeclarationParser.Parse(iterator, parser));
            } while (iterator.ConsumeIfMatch(TokenType.Comma));
        }

        iterator.Match(TokenType.CloseParen);
        iterator.Match(TokenType.GoesTo);

        var body = Expression.Parse(parser);

        return new LambdaExpression(parameters, body, isStatic);
    }

    public static AstNode Parse(TokenIterator iterator, Parser parser) => Parse(iterator, parser, isStatic: false);
}
