using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// `union Content(string, object);` — a union of existing types, the form C# uses for its union declarations.
public sealed class UnionDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Match(TokenType.Identifier);
        var includes = new List<MixinReference>();
        var typeParameters = ClassDeclarationParser.ParseTypeParameters(parser);

        if (iterator.IsMatch(TokenType.OpenCurly))
        {
            while (iterator.ConsumeIfMatch(TokenType.Includes))
                includes.AddRange(MixinReferenceParser.ParseList(parser));

            var members = ParsingHelpers.ParseDeclarationMembers<AstNode>(parser);
            return new UnionDeclaration(nameToken.Text, [], members, isMemoryUnion: true, includes);
        }

        iterator.Match(TokenType.OpenParen);

        var caseTypes = new List<TypeName>();
        while (!iterator.IsMatch(TokenType.CloseParen) && !iterator.AtEnd)
        {
            caseTypes.Add(TypeNameParser.Parse(parser));

            if (!iterator.IsMatch(TokenType.CloseParen))
            {
                iterator.Match(TokenType.Comma);
            }
        }

        if (caseTypes.Count == 0)
        {
            parser.AddError("A union needs at least one case type");
        }

        iterator.Match(TokenType.CloseParen);

        while (iterator.ConsumeIfMatch(TokenType.Includes))
            includes.AddRange(MixinReferenceParser.ParseList(parser));

        var genericConstraints = ClassDeclarationParser.ParseGenericConstraints(parser);

        iterator.Match(TokenType.Semicolon);

        return new UnionDeclaration(nameToken.Text, caseTypes, includes: includes, typeParameters: typeParameters,
            genericConstraints: genericConstraints);
    }
}