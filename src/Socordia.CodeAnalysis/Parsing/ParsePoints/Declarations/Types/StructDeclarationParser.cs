using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class StructDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;

        var nameToken = iterator.Match(TokenType.Identifier);
        var typeParameters = ClassDeclarationParser.ParseTypeParameters(parser, out var typeParameterDefaults,
            out var typeParameterVariances);
        var includes = new List<MixinReference>();

        // A primary constructor looks like C#'s: the parameters follow the type's name.
        var primaryParameters = new List<ParameterDeclaration>();
        if (iterator.ConsumeIfMatch(TokenType.OpenParen))
        {
            primaryParameters = ParameterDeclarationParser.ParseList(parser);
        }

        while (iterator.ConsumeIfMatch(TokenType.Includes))
            includes.AddRange(MixinReferenceParser.ParseList(parser));

        var genericConstraints = ClassDeclarationParser.ParseGenericConstraints(parser);
        var members = ParsingHelpers.ParseDeclarationMembers<AstNode>(parser);

        return new StructDeclaration(nameToken.Text, null, [], members, includes, primaryParameters, typeParameters,
            genericConstraints, typeParameterDefaults, typeParameterVariances);
    }
}