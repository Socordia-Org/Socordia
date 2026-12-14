using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class ClassDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;

        var nameToken = iterator.Match(TokenType.Identifier);

        // A primary constructor looks like C#'s: the parameters follow the type's name.
        var primaryParameters = new List<ParameterDeclaration>();
        if (iterator.ConsumeIfMatch(TokenType.OpenParen))
        {
            primaryParameters = ParameterDeclarationParser.ParseList(parser);
        }

        var inheritances = new List<TypeName>();
        TypeName? baseType = null;
        var includes = new List<MixinReference>();

        if (iterator.ConsumeIfMatch(TokenType.Colon))
        {
            inheritances = ParsingHelpers.ParseSeperated(parser, TokenType.OpenCurly, TypeNameParser.Parse,
                TokenType.Comma, false);
        }

        var implementsParsed = false;
        var extendsParsed = false;

        while (iterator.IsMatch(TokenType.Implements) || iterator.IsMatch(TokenType.Extends) ||
               iterator.IsMatch(TokenType.Includes))
        {
            if (iterator.Current.Type == TokenType.Implements && !implementsParsed)
            {
                iterator.NextToken();
                inheritances = ParsingHelpers.ParseSeperated(parser, TokenType.OpenCurly, TypeNameParser.Parse,
                    TokenType.Comma, false);
                implementsParsed = true;
            }
            else if (iterator.Current.Type == TokenType.Extends && !extendsParsed)
            {
                iterator.NextToken();
                baseType = TypeNameParser.Parse(parser);
                extendsParsed = true;
            }
            else if (iterator.Current.Type == TokenType.Includes)
            {
                iterator.NextToken();
                includes.AddRange(MixinReferenceParser.ParseList(parser));
            }
        }

        var members = ParsingHelpers.ParseDeclarationMembers<AstNode>(parser);
        return new ClassDeclaration(nameToken.Text, baseType, inheritances, members, includes, primaryParameters);
    }
}