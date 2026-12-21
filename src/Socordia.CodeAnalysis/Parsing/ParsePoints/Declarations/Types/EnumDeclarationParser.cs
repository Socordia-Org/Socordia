using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class EnumDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;

        var nameToken = iterator.Match(TokenType.Identifier);

        // An enum without a written base type is an `i32`, which its name stands for in the text.
        TypeName baseType = new SimpleTypeName("i32") { Span = (nameToken.Start, nameToken.End) };
        if (iterator.ConsumeIfMatch(TokenType.Colon))
        {
            baseType = TypeNameParser.Parse(parser);
        }

        var includes = new List<MixinReference>();
        while (iterator.IsMatch(TokenType.Includes))
        {
            iterator.NextToken();
            includes.AddRange(MixinReferenceParser.ParseList(parser));
        }

        iterator.Match(TokenType.OpenCurly);

        var members =
            ParsingHelpers.ParseSeperated<EnumMemberDeclarationParser, EnumMemberDeclaration>(parser,
                TokenType.CloseCurly);

        return new EnumDeclaration(nameToken.Text, baseType, members, includes);
    }
}