using Loyc.Syntax;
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

        var nameToken = ParsingHelpers.AnyName(iterator);
        var name = new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) };

        AstNode? returnType = new SimpleTypeName("none");
        iterator.Match(TokenType.OpenParen);

        var parameters = ParameterDeclarationParser.ParseList(parser);

        var generics = new List<AstNode>();
        while (iterator.IsMatch(TokenType.Where))
        {
            iterator.NextToken();
            var genericName = LNode.Id(iterator.Match(TokenType.Identifier).Text);
            iterator.Match(TokenType.Colon);
            var bases = new List<AstNode>();
            do
            {
                if (iterator.IsMatch(TokenType.Comma))
                {
                    iterator.NextToken();
                }

                bases.Add(TypeNameParser.Parse(parser));
            } while (iterator.IsMatch(TokenType.Comma));

            //generics.Add(LNode.Call(Symbols.Where, LNode.List(genericName, LNode.Call(CodeSymbols.Base, bases))));
        }

        if (iterator.ConsumeIfMatch(TokenType.Arrow))
        {
            returnType = TypeNameParser.ParseUnion(parser);
        }
        else if (iterator.ConsumeIfMatch(TokenType.Colon))
        {
            returnType = TypeNameParser.ParseUnion(parser);
        }

        return new Signature(name, returnType, parameters, generics)
        {
            Span = (nameToken.Start, parser.Iterator.Prev.End)
        };
    }
}