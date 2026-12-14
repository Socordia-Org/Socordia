using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class TypeAliasDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        // using <identifier> as <identifier>. `as` here names an alias, not a cast, so it is read directly.
        var keywordToken = iterator.Prev;
        var name = iterator.Match(TokenType.Identifier);
        iterator.Match(TokenType.As);
        var target = iterator.Match(TokenType.Identifier);

        iterator.Match(TokenType.Semicolon);

        var expr = new BinaryOperatorExpression("as",
            new Identifier(name.Text) { Span = (name.Start, name.End) },
            new Identifier(target.Text) { Span = (target.Start, target.End) })
        {
            Span = (name.Start, target.End)
        };
        return new TypeAliasDeclaration(expr);
    }
}