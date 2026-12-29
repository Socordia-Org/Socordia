using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class NominalTypeDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        // `nominal type Name = Base;`: the `type` keyword follows the `nominal` keyword that started the declaration.
        iterator.Match(TokenType.Type);

        var nameToken = ParsingHelpers.Name(iterator);

        iterator.Match(TokenType.EqualsToken);

        var baseType = TypeNameParser.Parse(parser);

        iterator.Match(TokenType.Semicolon);

        return new NominalTypeDeclaration(nameToken.Text, baseType);
    }
}
