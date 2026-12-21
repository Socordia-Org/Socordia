using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;

public sealed class InitializerListExpression : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var elements = parser.ParseArrayElements();
        return SyntaxTree.ArrayInstantiation(elements);
    }
}