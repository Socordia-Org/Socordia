using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;

public sealed class StackAllocExpressionParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        //stackalloc mut i32[count]

        // Without `mut` the block is an immutable array, so its elements cannot be written. `mut` makes it writable.
        var mutable = iterator.ConsumeIfMatch(TokenType.Mutable);

        var elementType = TypeNameParser.Parse(parser);

        iterator.Match(TokenType.OpenSquare);

        var count = Expression.Parse(parser);

        iterator.Match(TokenType.CloseSquare);

        return new StackAllocExpression(elementType, count, mutable);
    }
}
