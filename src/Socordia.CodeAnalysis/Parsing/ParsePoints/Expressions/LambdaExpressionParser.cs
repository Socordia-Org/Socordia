using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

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
                parameters.Add(ParseLambdaParameter(iterator, parser));
            } while (iterator.ConsumeIfMatch(TokenType.Comma));
        }

        iterator.Match(TokenType.CloseParen);
        iterator.Match(TokenType.GoesTo);

        // A `{` after the arrow starts a block body, whose statements may assign variables; otherwise the body is one
        // expression.
        var body = iterator.IsMatch(TokenType.OpenCurly)
            ? Statement.ParseBlock(parser)
            : Expression.Parse(parser);

        return new LambdaExpression(parameters, body, isStatic);
    }

    public static AstNode Parse(TokenIterator iterator, Parser parser) => Parse(iterator, parser, isStatic: false);

    // A lambda parameter may leave out its type: `x => ...` or `(x, y) => ...`. The type then comes from the delegate the
    // lambda is bound to. With a `:` the parameter is written like a function parameter.
    private static ParameterDeclaration ParseLambdaParameter(TokenIterator iterator, Parser parser)
    {
        if (iterator.Peek(1).Type == TokenType.Colon)
        {
            return (ParameterDeclaration)ParameterDeclarationParser.Parse(iterator, parser);
        }

        var name = ParsingHelpers.Name(iterator);
        return new ParameterDeclaration(new NoTypeName(), name.Text, null, false, [], isOut: false);
    }
}
