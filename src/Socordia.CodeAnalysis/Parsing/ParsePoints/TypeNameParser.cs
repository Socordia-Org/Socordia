using Loyc.Syntax;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints;

public sealed class TypeNameParser
{
    public static TypeName Parse(Parser parser)
    {
        TypeName typeNode;
        var iterator = parser.Iterator;
        var typeToken = iterator.Current;

        if (iterator.ConsumeIfMatch(TokenType.Unit))
        {
            var (units, operators) = UnitExpressionParser.Parse(iterator);

            // The span starts at `unit`, so tools can tell a unit type from the `unit` declaration keyword.
            return new UnitTypeName(new SimpleTypeName(ParsingUtils.CompositeUnitName(units, operators)))
            {
                Span = (typeToken.Start, iterator.Prev.End)
            };
        }

        if (iterator.IsMatch(TokenType.Dollar))
        {
            // A `$` placeholder stands where a type is expected, so a mixin can take a type as a parameter:
            // `func Make() -> $target`. The expander replaces it before the declaration is used.
            iterator.NextToken();
            var placeholder = iterator.Match(TokenType.Identifier).Text;

            typeNode = new SimpleTypeName("$" + placeholder);
        }
        else if (iterator.IsMatch(TokenType.Identifier))
        {
            var typename = iterator.Match(TokenType.Identifier).Text;
            var args = new List<TypeName>();

            typeNode = new SimpleTypeName(typename);

            if (iterator.IsMatch(TokenType.Dot))
            {
                while (iterator.IsMatch(TokenType.Dot))
                {
                    iterator.NextToken();

                    var id = iterator.Match(TokenType.Identifier);
                    typeNode.Children.Add(new SimpleTypeName(id.Text));
                }

                typeNode = new QualifiedTypeName((SimpleTypeName)typeNode);
            }

            if (iterator.IsMatch(TokenType.Star))
            {
                iterator.NextToken();
                typeNode = new PointerTypeName(typeNode, PointerKind.Transient);
            }

            if (iterator.IsMatch(TokenType.Ampersand))
            {
                iterator.NextToken();
                typeNode = new PointerTypeName(typeNode, PointerKind.Reference);
            }
            else if (iterator.IsMatch(TokenType.OpenSquare))
            {
                typeNode = ParseArrayType(iterator, typeNode);
            }
            else if (iterator.IsMatch(TokenType.LessThan))
            {
                typeNode = ParseGenericType(iterator, parser, typename, args);
            }
        }
        else if (iterator.IsMatch(TokenType.None))
        {
            typeNode = new SimpleTypeName("none");
            iterator.NextToken();
        }
        /*
        else if (iterator.IsMatch(TokenType.OpenParen))
        {
            typeNode = ParseFunctionOrTupleType(iterator, parser, typeToken);
        }*/
        else
        {
            parser.AddError("Expected Identifier, TupleType or Function-Signature as TypeLiteral, but got " +
                            TokenIterator.GetTokenRepresentation(iterator.Current.Type));

            typeNode = new NoTypeName();
            iterator.NextToken();
        }

        return typeNode;
    }

    public static bool TryParse(Parser parser, out TypeName node)
    {
        var cursor = parser.Iterator.Position;
        node = Parse(parser);

        if (node == null)
        {
            parser.Iterator.Position = cursor;
            return false;
        }

        return true;
    }

/*
    private static LNode ParseFunctionOrTupleType(TokenIterator iterator, Parser parser, Token typeToken)
    {
        LNode typeNode;
        iterator.Match(TokenType.OpenParen);

        var parameters = new List<AstNode>();
        while (parser.Iterator.Current.Type != TokenType.CloseParen)
        {
            parameters.Add(Parse(iterator, parser));

            if (parser.Iterator.Current.Type != TokenType.CloseParen)
            {
                parser.Iterator.Match(TokenType.Comma);
            }
        }

        parser.Iterator.Match(TokenType.CloseParen);

        if (iterator.Current.Type == TokenType.Arrow)
        {
            iterator.NextToken();

            var returnType = Parse(iterator, parser);

            typeNode = SyntaxTree.Factory.Call(CodeSymbols.Fn,
                    LNode.List(returnType, LNode.Missing, LNode.Call(CodeSymbols.AltList, parameters)));
        }
        else
        {
            typeNode = SyntaxTree.Factory.Tuple(parameters);
        }

        return typeNode;
    }
*/
    private static TypeName ParseGenericType(TokenIterator iterator, Parser parser, string typename,
        List<TypeName> args)
    {
        TypeName typeNode;
        iterator.NextToken();

        while (!iterator.IsMatch(TokenType.GreaterThan))
        {
            if (iterator.IsMatch(TokenType.Identifier))
            {
                args.Add(Parse(parser));
            }

            if (!iterator.IsMatch(TokenType.GreaterThan))
            {
                iterator.Match(TokenType.Comma);
            }
        }

        iterator.Match(TokenType.GreaterThan);

        typeNode = new GenericTypeName(typename, args);
        return typeNode;
    }

    private static TypeName ParseArrayType(TokenIterator iterator, TypeName elementType)
    {
        iterator.NextToken();

        var dimensions = 1;

        while (iterator.IsMatch(TokenType.Comma))
        {
            dimensions++;

            iterator.NextToken();
        }

        iterator.Match(TokenType.CloseSquare);

        return new ArrayTypeName(elementType, dimensions);
    }
}