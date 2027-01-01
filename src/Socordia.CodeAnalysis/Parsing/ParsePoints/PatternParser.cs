using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Patterns;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing.Precedences;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints;

public static class PatternParser
{
    public static Pattern Parse(TokenIterator iterator, Parser parser, bool allowBindingIdentifier = false)
    {
        using var nesting = parser.Nest();
        var start = iterator.Current;
        Pattern pattern;

        if (IsEmptyPattern(iterator))
        {
            iterator.NextToken();
            pattern = new EmptyPattern();
        }
        else if (allowBindingIdentifier && iterator.IsMatch(TokenType.Identifier)
            && IsBindingTerminator(iterator.Peek(1).Type))
        {
            pattern = ParseBinding(iterator);
        }
        else if (iterator.IsMatch(TokenType.OpenParen))
        {
            pattern = ParseTuplePattern(iterator, parser);
        }
        else if (iterator.IsMatch(TokenType.OpenCurly))
        {
            pattern = ParsePropertyPattern(iterator, parser, null);
        }
        else if (iterator.IsMatch(TokenType.Underscore))
        {
            iterator.NextToken();
            pattern = new DiscardPattern();
        }
        else if (iterator.IsMatch(TokenType.RangeOperator, TokenType.RangeUntilOperator))
        {
            pattern = ParseOpenRange(iterator, parser);
        }
        else if (IsConstantStart(iterator))
        {
            pattern = ParseConstantOrRange(iterator, parser);
        }
        else if (iterator.IsMatch(TokenType.Identifier))
        {
            pattern = ParseIdentifierPattern(iterator, parser);
        }
        else
        {
            parser.AddError("Expected a pattern, but got " +
                            TokenIterator.GetTokenRepresentation(iterator.Current.Type));
            if (!iterator.AtEnd)
            {
                iterator.NextToken();
            }
            pattern = new DiscardPattern();
        }

        if (pattern.Span is null)
        {
            pattern.Span = (start.Start, iterator.Prev.End);
        }

        return pattern;
    }

    // `empty` is a contextual keyword. It stays an ordinary type name when it continues as one, so `empty x`,
    // `empty(…)`, `empty.T` and `empty::member` keep their meaning.
    private static bool IsEmptyPattern(TokenIterator iterator) =>
        iterator.IsMatch(TokenType.Identifier) && iterator.Current.Text == "empty"
        && iterator.Peek(1).Type is not (TokenType.Identifier or TokenType.Dot or TokenType.ColonColon
            or TokenType.OpenParen or TokenType.LessThan);

    private static bool IsBindingTerminator(TokenType type) =>
        type is TokenType.Comma or TokenType.CloseParen or TokenType.CloseCurly;

    private static bool IsConstantStart(TokenIterator iterator) =>
        iterator.IsMatch(TokenType.StringLiteral, TokenType.CharLiteral, TokenType.Number, TokenType.HexNumber,
            TokenType.BinNumber, TokenType.TrueLiteral, TokenType.FalseLiteral, TokenType.Minus, TokenType.None);

    private static bool IsStaticMemberAhead(TokenIterator iterator)
    {
        var offset = 0;
        if (iterator.Peek(offset).Type != TokenType.Identifier)
        {
            return false;
        }

        offset++;
        while (iterator.Peek(offset).Type == TokenType.Dot
               && iterator.Peek(offset + 1).Type == TokenType.Identifier)
        {
            offset += 2;
        }

        return iterator.Peek(offset).Type == TokenType.ColonColon;
    }

    private static BindingPattern ParseBinding(TokenIterator iterator)
    {
        var token = iterator.NextToken();
        var identifier = new Identifier(token.Text) { Span = (token.Start, token.End) };
        return new BindingPattern(identifier) { Span = (token.Start, token.End) };
    }

    private static Pattern ParseTuplePattern(TokenIterator iterator, Parser parser)
    {
        var open = iterator.Match(TokenType.OpenParen);
        var elements = new List<Pattern>();
        var sawComma = false;

        while (!iterator.IsMatch(TokenType.CloseParen) && !iterator.IsMatch(TokenType.EOF))
        {
            elements.Add(Parse(iterator, parser, allowBindingIdentifier: true));
            if (iterator.ConsumeIfMatch(TokenType.Comma))
            {
                sawComma = true;
            }
            else
            {
                break;
            }
        }

        iterator.Match(TokenType.CloseParen);

        if (elements.Count == 1 && !sawComma)
        {
            return elements[0];
        }

        return new TuplePattern(elements) { Span = (open.Start, iterator.Prev.End) };
    }

    private static PropertyPattern ParsePropertyPattern(TokenIterator iterator, Parser parser, TypeName? type)
    {
        var open = iterator.Match(TokenType.OpenCurly);
        var properties = new List<PropertySubpattern>();

        while (!iterator.IsMatch(TokenType.CloseCurly) && !iterator.IsMatch(TokenType.EOF))
        {
            var nameToken = iterator.Current;
            if (!iterator.IsMatch(TokenType.Identifier))
            {
                parser.AddError("Expected a property name in the pattern, but got " +
                                TokenIterator.GetTokenRepresentation(nameToken.Type));
                iterator.NextToken();
                continue;
            }

            iterator.NextToken();
            var name = new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) };
            iterator.Match(TokenType.Colon);
            var subpattern = Parse(iterator, parser, allowBindingIdentifier: true);
            properties.Add(new PropertySubpattern(name, subpattern)
            {
                Span = (nameToken.Start, iterator.Prev.End)
            });

            if (!iterator.ConsumeIfMatch(TokenType.Comma))
            {
                break;
            }
        }

        iterator.Match(TokenType.CloseCurly);
        return new PropertyPattern(type, properties) { Span = (open.Start, iterator.Prev.End) };
    }

    private static RangePattern ParseOpenRange(TokenIterator iterator, Parser parser)
    {
        var start = iterator.Current;
        var operatorToken = iterator.NextToken();
        var exclusive = operatorToken.Type == TokenType.RangeUntilOperator;

        AstNode? end = null;
        if (!IsPatternTerminator(iterator.Current.Type))
        {
            end = ParseConstantValue(iterator, parser);
        }

        return new RangePattern(null, end, exclusive) { Span = (start.Start, iterator.Prev.End) };
    }

    private static Pattern ParseConstantOrRange(TokenIterator iterator, Parser parser)
    {
        var start = iterator.Current;
        var value = ParseConstantValue(iterator, parser);

        if (iterator.IsMatch(TokenType.RangeOperator, TokenType.RangeUntilOperator))
        {
            var operatorToken = iterator.NextToken();
            var exclusive = operatorToken.Type == TokenType.RangeUntilOperator;

            AstNode? end = null;
            if (!IsPatternTerminator(iterator.Current.Type))
            {
                end = ParseConstantValue(iterator, parser);
            }

            return new RangePattern(value, end, exclusive) { Span = (start.Start, iterator.Prev.End) };
        }

        return new ConstantPattern(value) { Span = (start.Start, iterator.Prev.End) };
    }

    private static bool IsPatternTerminator(TokenType type) =>
        type is TokenType.GoesTo or TokenType.Colon or TokenType.Comma or TokenType.CloseParen
            or TokenType.CloseCurly or TokenType.When or TokenType.EOF or TokenType.Semicolon;

    private static AstNode ParseConstantValue(TokenIterator iterator, Parser parser)
    {
        return Expression.Parse(parser, null, (int)BinaryOpPrecedences.Range);
    }

    private static Pattern ParseIdentifierPattern(TokenIterator iterator, Parser parser)
    {
        var start = iterator.Current;

        if (IsStaticMemberAhead(iterator))
        {
            return ParseConstantOrRange(iterator, parser);
        }

        // Tags are not part of a pattern type, so `Circle c` does not read `Circle` as a tag on `c`.
        var type = TypeNameParser.ParseAttributeName(parser);

        if (iterator.IsMatch(TokenType.OpenParen))
        {
            iterator.NextToken();
            var elements = new List<Pattern>();
            while (!iterator.IsMatch(TokenType.CloseParen) && !iterator.IsMatch(TokenType.EOF))
            {
                elements.Add(Parse(iterator, parser, allowBindingIdentifier: true));
                if (!iterator.ConsumeIfMatch(TokenType.Comma))
                {
                    break;
                }
            }
            iterator.Match(TokenType.CloseParen);
            return new PositionalPattern(type, elements) { Span = (start.Start, iterator.Prev.End) };
        }

        if (iterator.IsMatch(TokenType.OpenCurly))
        {
            var propertyPattern = ParsePropertyPattern(iterator, parser, type);
            propertyPattern.Span = (start.Start, iterator.Prev.End);
            return propertyPattern;
        }

        Identifier? binding = null;
        if (iterator.IsMatch(TokenType.Identifier))
        {
            var bindingToken = iterator.NextToken();
            binding = new Identifier(bindingToken.Text) { Span = (bindingToken.Start, bindingToken.End) };
        }

        if (binding is not null)
        {
            return new TypePattern(type, binding) { Span = (start.Start, iterator.Prev.End) };
        }

        return new NamePattern(type) { Span = (start.Start, iterator.Prev.End) };
    }
}
