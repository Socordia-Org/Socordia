using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;

public sealed class NoneExpressionParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        return new NoneLiteral();
    }
}