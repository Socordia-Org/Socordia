using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints;

public sealed class SignatureParser
{
    public static Signature Parse(Parser parser)
    {
        var iterator = parser.Iterator;

        var nameToken = ParsingHelpers.AnyName(iterator, allowArguments: false);
        var name = new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) };
        var typeParameters = ClassDeclarationParser.ParseTypeParameters(parser, out var typeParameterDefaults,
            out var typeParameterVariances);

        AstNode? returnType = new SimpleTypeName("none");
        iterator.Match(TokenType.OpenParen);

        var parameters = ParameterDeclarationParser.ParseList(parser, allowFieldLoop: true);

        if (iterator.ConsumeIfMatch(TokenType.Arrow))
        {
            returnType = TypeNameParser.ParseUnion(parser);
        }
        else if (iterator.ConsumeIfMatch(TokenType.Colon))
        {
            returnType = TypeNameParser.ParseUnion(parser);
        }

        var genericConstraints = ClassDeclarationParser.ParseGenericConstraints(parser);
        var generics = new List<AstNode>();

        return new Signature(name, returnType, parameters, generics, typeParameters, genericConstraints,
            typeParameterDefaults, typeParameterVariances)
        {
            Span = (nameToken.Start, parser.Iterator.Prev.End)
        };
    }
}