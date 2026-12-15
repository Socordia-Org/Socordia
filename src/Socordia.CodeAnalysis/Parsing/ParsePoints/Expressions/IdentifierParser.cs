using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;

public sealed class IdentifierParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Peek(-1);

        if (LooksLikeGenericType(iterator))
        {
            // The first identifier was consumed before the parse point was called. Rewind so the type parser reads
            // the complete name, including a namespace qualification and the type arguments.
            iterator.Position -= 1;
            var type = TypeNameParser.Parse(parser);

            if (iterator.Current.Type == TokenType.OpenSquare)
            {
                iterator.NextToken();

                return SyntaxTree.ArrayInstantiation(type, Expression.ParseList(parser, TokenType.CloseSquare));
            }

            return type;
        }

        var nameExpression = new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) };

        if (LooksLikeGenericCall(iterator, nameToken.End))
        {
            var typeArguments = TypeNameParser.ParseGenericArguments(parser);
            iterator.Match(TokenType.OpenParen);
            var arguments = Expression.ParseList(parser, TokenType.CloseParen);
            return new CallExpression(nameExpression, arguments, typeArguments);
        }

        if (iterator.Current.Type == TokenType.OpenSquare)
        {
            iterator.NextToken();

            return SyntaxTree.ArrayInstantiation(nameExpression, Expression.ParseList(parser, TokenType.CloseSquare));
        }

        if (iterator.Current.Type == TokenType.OpenParen)
        {
            iterator.NextToken();

            var arguments = Expression.ParseList(parser, TokenType.CloseParen);

            return new CallExpression(nameExpression, arguments);
        }

        return nameExpression;
    }

    // `foo<T>(...)`, `obj.Method<T>(...)` and `Type::Method<T>(...)`: the type arguments are followed directly by
    // the call's opening parenthesis. The `<` has to touch the name, so `a < b > (c)` stays a comparison.
    private static bool LooksLikeGenericCall(TokenIterator iterator, int nameEnd)
    {
        if (iterator.Current.Type != TokenType.LessThan || iterator.Current.Start != nameEnd)
        {
            return false;
        }

        var depth = 0;
        var offset = 0;
        while (true)
        {
            var token = iterator.Peek(offset);
            if (token.Type == TokenType.EOF)
            {
                return false;
            }

            if (token.Type == TokenType.LessThan)
            {
                depth++;
            }
            else if (token.Type == TokenType.GreaterThan)
            {
                depth--;
                if (depth == 0)
                {
                    return iterator.Peek(offset + 1).Type == TokenType.OpenParen;
                }
            }
            else if (token.Type is not (TokenType.Identifier or TokenType.Dot or TokenType.Comma
                         or TokenType.OpenSquare or TokenType.CloseSquare))
            {
                return false;
            }

            offset++;
        }
    }

    // `List<string>::new(...)` and `System.Collections.Generic.List<string>::new(...)` start like a comparison
    // (`List < string ...`). The matching `>` directly followed by `::` or `[` tells the parser this is a type.
    private static bool LooksLikeGenericType(TokenIterator iterator)
    {
        var offset = 0;

        while (iterator.Peek(offset).Type == TokenType.Dot && iterator.Peek(offset + 1).Type == TokenType.Identifier)
        {
            offset += 2;
        }

        if (iterator.Peek(offset).Type != TokenType.LessThan)
        {
            return false;
        }

        var depth = 0;
        while (true)
        {
            var token = iterator.Peek(offset);
            if (token.Type == TokenType.EOF)
            {
                return false;
            }

            if (token.Type == TokenType.LessThan)
            {
                depth++;
            }
            else if (token.Type == TokenType.GreaterThan)
            {
                depth--;
                if (depth == 0)
                {
                    offset++;
                    break;
                }
            }

            offset++;
        }

        return iterator.Peek(offset).Type is TokenType.ColonColon or TokenType.OpenSquare;
    }
}