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

        var expr = new BinaryOperatorExpression("as", new Identifier(name.Text), new Identifier(target.Text));
        return new TypeAliasDeclaration(expr);
    }
}