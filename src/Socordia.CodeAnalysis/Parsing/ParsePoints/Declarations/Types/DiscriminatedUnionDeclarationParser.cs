using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Declarations.DU;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public class DiscriminatedUnionDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Match(TokenType.Identifier);
        iterator.Match(TokenType.EqualsToken);

        var types = new List<DiscriminatedType>();

        // A variant is introduced by a pipe. Without one the declaration is broken, so the loop stops there
        // instead of reading the following tokens as variants.
        while (iterator.ConsumeIfMatch(TokenType.Pipe))
        {
            types.Add(ParseType(iterator, parser));
        }

        if (types.Count == 0)
        {
            iterator.Match(TokenType.Pipe);
        }

        iterator.Match(TokenType.Semicolon);

        return new DiscriminatedUnionDeclaration(nameToken.Text, types);
    }

    public static DiscriminatedType ParseType(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Match(TokenType.Identifier);

        iterator.Match(TokenType.OpenParen);

        var parameters = ParseParameterDeclarations(iterator, parser);

        return new DiscriminatedType(nameToken.Text, parameters);
    }

    public static List<ParameterDeclaration> ParseParameterDeclarations(TokenIterator iterator, Parser parser)
    {
        // The list parser matches the closing paren on its own, so a broken list (a missing comma, an unexpected
        // token) recovers here instead of spinning.
        return ParameterDeclarationParser.ParseList(parser);
    }
}