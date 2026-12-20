using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class InterfaceDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;

        var nameToken = iterator.Match(TokenType.Identifier);
        var typeParameters = ClassDeclarationParser.ParseTypeParameters(parser, out var typeParameterDefaults,
            out var typeParameterVariances);
        var inheritances = new List<TypeName>();

        if (iterator.ConsumeIfMatch(TokenType.Colon))
        {
            inheritances = ParsingHelpers.ParseSeperated(parser, TokenType.OpenCurly, TypeNameParser.Parse,
                TokenType.Comma, false);
        }

        var includes = new List<MixinReference>();

        while (iterator.ConsumeIfMatch(TokenType.Includes))
            includes.AddRange(MixinReferenceParser.ParseList(parser));

        var genericConstraints = ClassDeclarationParser.ParseGenericConstraints(parser);
        var members = ParsingHelpers.ParseDeclarationMembers<AstNode>(parser);

        return new InterfaceDeclaration(nameToken.Text, inheritances, members, includes, typeParameters,
            genericConstraints, typeParameterDefaults, typeParameterVariances);
    }
}