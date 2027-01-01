using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints;

public sealed class TypeNameParser
{
    public static TypeName Parse(Parser parser) => Parse(parser, allowTags: true);

    // An attribute name is never a tagged type: `@Foo value` names the attribute `Foo` and the parameter `value`,
    // not a tag `Foo` on the type `value`.
    public static TypeName ParseAttributeName(Parser parser) => Parse(parser, allowTags: false);

    private static TypeName Parse(Parser parser, bool allowTags)
    {
        var startToken = parser.Iterator.Current;

        var node = ParseCore(parser, allowTags);

        // A type name takes the text it was read from, so a tool can point at it instead of searching its parent.
        if (node is not null && node.Span is null && parser.Iterator.Prev.End >= startToken.Start)
            node.Span = (startToken.Start, parser.Iterator.Prev.End);

        return node;
    }

    // A type that may be a disjunction: T1 | T2. Only the positions that take a type declaration use it, so a | in an
    // expression is still the bitwise operator. A single type is returned as it is. Parentheses group a disjunction so
    // it can itself be a member of another disjunction, for example `(string | i32) | bool`.
    public static TypeName ParseUnion(Parser parser)
    {
        var first = Parse(parser);

        if (!parser.Iterator.IsMatch(TokenType.Pipe))
        {
            return first;
        }

        var members = new List<TypeName> { first };
        while (parser.Iterator.ConsumeIfMatch(TokenType.Pipe))
        {
            members.Add(Parse(parser));
        }

        return new DisjunctionTypeName(members);
    }
    private static TypeName ParseCore(Parser parser, bool allowTags = true)
    {
        using var nesting = parser.Nest();
        TypeName typeNode;
        var iterator = parser.Iterator;
        var typeToken = iterator.Current;

        // `positive even i32`: bare identifiers before another type start are tags. A qualified, generic, array or
        // pointer type keeps its single name, because a `.`, `<`, `[` or `*` follows it instead of a type.
        var tags = new List<SimpleTypeName>();
        while (allowTags && iterator.IsMatch(TokenType.Identifier) && StartsType(iterator.Peek(1).Type))
        {
            var tagToken = iterator.Match(TokenType.Identifier);
            tags.Add(new SimpleTypeName(tagToken.Text) { Span = (tagToken.Start, tagToken.End) });
        }

        if (tags.Count > 0)
        {
            var baseType = ParseCore(parser, allowTags);
            return new TaggedTypeName(tags, baseType);
        }

        var isMutable = iterator.ConsumeIfMatch(TokenType.Mutable);

        if (iterator.ConsumeIfMatch(TokenType.Unit))
        {
            if (isMutable)
            {
                parser.AddError("'mut' is only supported on single-dimensional array types");
            }

            var (units, operators) = UnitExpressionParser.Parse(iterator);

            // The canonical name is what the type lookup uses; the written name keeps the case of a prefix for the
            // prefix automation (`kW` would otherwise read as `KW`).
            // The span starts at `unit`, so tools can tell a unit type from the `unit` declaration keyword.
            return new UnitTypeName(new SimpleTypeName(ParsingUtils.CompositeUnitName(units, operators)),
                ParsingUtils.WrittenUnitName(units, operators))
            {
                Span = (typeToken.Start, iterator.Prev.End)
            };
        }

        if (iterator.IsMatch(TokenType.Dollar))
        {
            // A `$` placeholder stands where a type is expected, so a mixin can take a type as a parameter:
            // `func Make() -> $target`. The expander replaces it before the declaration is used.
            var dollarToken = iterator.NextToken();
            var placeholder = iterator.IsMatch(TokenType.TypeOf) ? iterator.NextToken() : iterator.Match(TokenType.Identifier);

            var written = "$" + placeholder.Text;
            var end = placeholder.End;

            // `$typeof(Type.member)` names the type of a member, so its path belongs to the placeholder.
            if (placeholder.Text == "typeof" && iterator.IsMatch(TokenType.OpenParen))
            {
                while (!iterator.IsMatch(TokenType.CloseParen) && !iterator.IsMatch(TokenType.EOF))
                    iterator.NextToken();

                end = iterator.Match(TokenType.CloseParen).End;
                written = parser.Document.Text.Substring(dollarToken.Start, end - dollarToken.Start).ToString();
            }

            typeNode = new SimpleTypeName(written)
            {
                Span = (dollarToken.Start, end)
            };

            // A placeholder takes the same array and pointer suffixes as a name, so `mut $elementType[]` is an array.
            typeNode = ParsePostfix(parser, iterator, typeNode, allowGeneric: false);
        }
        else if (iterator.IsMatch(TokenType.Identifier))
        {
            var nameToken = iterator.Match(TokenType.Identifier);
            var typename = nameToken.Text;

            typeNode = new SimpleTypeName(typename) { Span = (nameToken.Start, nameToken.End) };

            if (iterator.IsMatch(TokenType.Dot))
            {
                while (iterator.IsMatch(TokenType.Dot))
                {
                    iterator.NextToken();

                    var id = iterator.Match(TokenType.Identifier);
                    typeNode.Children.Add(new SimpleTypeName(id.Text) { Span = (id.Start, id.End) });
                }

                typeNode = new QualifiedTypeName((SimpleTypeName)typeNode);
            }

            var isGeneric = false;
            var suffixes = 0;
            while (true)
            {
                CheckSuffixCount(parser, ++suffixes);

                if (iterator.IsMatch(TokenType.Star))
                {
                    iterator.NextToken();
                    typeNode = new PointerTypeName(typeNode, PointerKind.Transient);
                }
                else if (iterator.IsMatch(TokenType.Ampersand))
                {
                    iterator.NextToken();
                    typeNode = new PointerTypeName(typeNode, PointerKind.Reference);
                }
                else if (iterator.IsMatch(TokenType.OpenSquare)
                         && iterator.Peek(1).Type is TokenType.CloseSquare or TokenType.Comma)
                {
                    typeNode = ParseArrayType(iterator, typeNode);
                }
                else if (!isGeneric && iterator.IsMatch(TokenType.LessThan))
                {
                    typeNode = ParseGenericType(iterator, parser, typeNode);
                    isGeneric = true;
                }
                else
                {
                    break;
                }
            }
        }
        else if (iterator.IsMatch(TokenType.Underscore))
        {
            // `_` is a placeholder in a tag base type, so an overload can name a generic collection or an array whose
            // element type is left open: `System.Collections.Generic.List<_>`, `_[]`.
            var placeholder = iterator.NextToken();
            typeNode = new SimpleTypeName("_") { Span = (placeholder.Start, placeholder.End) };
        }
        else if (iterator.IsMatch(TokenType.None))
        {
            typeNode = new SimpleTypeName("none");
            iterator.NextToken();
        }
        else if (iterator.IsMatch(TokenType.OpenParen))
        {
            typeNode = ParseTupleType(iterator, parser);
            typeNode = ParsePostfix(parser, iterator, typeNode, allowGeneric: false);
        }
        else
        {
            parser.AddError("Expected Identifier, TupleType or Function-Signature as TypeLiteral, but got " +
                            TokenIterator.GetTokenRepresentation(iterator.Current.Type));

            typeNode = new NoTypeName();
            iterator.NextToken();
        }

        if (!isMutable)
            return typeNode;

        if (typeNode is ArrayTypeName { Dimensions: 1 } array)
        {
            array.IsMutable = true;
            return array;
        }

        parser.AddError("'mut' is only supported on single-dimensional array types");
        return typeNode;
    }

    // (T1, T2): a tuple of at least two types. (T) groups a type, including a disjunction, and is not a tuple.
    // `(x: i32, y: i32)` names an element; a plain type is positional. The name is an identifier followed by `:`, which
    // no type starts with, so it is unambiguous.
    private static TypeName ParseTupleType(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.OpenParen);

        var elements = new List<TypeName>();
        var names = new List<string?>();
        do
        {
            if (iterator.IsMatch(TokenType.Identifier) && iterator.Peek(1).Type == TokenType.Colon)
            {
                names.Add(iterator.NextToken().Text);
                iterator.NextToken();
            }
            else
            {
                names.Add(null);
            }

            elements.Add(ParseUnion(parser));
        }
        while (iterator.IsMatch(TokenType.Comma) && iterator.NextToken().Type != TokenType.CloseParen);

        iterator.Match(TokenType.CloseParen);

        if (elements.Count == 1)
        {
            return elements[0];
        }

        if (elements.Count < 2)
        {
            parser.AddError("A tuple type needs at least two element types");
        }

        CheckDuplicateElementNames(names, parser);

        var tuple = new TupleTypeName(elements);
        tuple.ElementNames.AddRange(names);
        return tuple;
    }

    private static void CheckDuplicateElementNames(List<string?> names, Parser parser)
    {
        var seen = new HashSet<string>();
        foreach (var name in names.OfType<string>())
        {
            if (!seen.Add(name))
            {
                parser.AddError($"Tuple element name '{name}' is used more than once");
            }
        }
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

    public static List<TypeName> ParseGenericArguments(Parser parser)
    {
        var iterator = parser.Iterator;
        var args = new List<TypeName>();
        iterator.Match(TokenType.LessThan);

        while (!iterator.IsMatch(TokenType.GreaterThan) && !iterator.AtEnd)
        {
            var position = iterator.Position;
            args.Add(ParseUnion(parser));

            if (iterator.IsMatch(TokenType.Comma))
            {
                iterator.NextToken();
            }
            else if (!iterator.IsMatch(TokenType.GreaterThan))
            {
                if (iterator.Position == position)
                {
                    iterator.NextToken();
                }
                else
                {
                    iterator.Match(TokenType.Comma);
                }
            }
        }

        iterator.Match(TokenType.GreaterThan);
        return args;
    }

    private static bool StartsType(TokenType type) =>
        type is TokenType.Identifier or TokenType.None or TokenType.Dollar or TokenType.OpenParen
            or TokenType.Mutable;

    // Postfix type constructors after a primary type. A parenthesized group can carry array and pointer suffixes too,
    // for example `(string | i32)[]`.
    private static TypeName ParsePostfix(Parser parser, TokenIterator iterator, TypeName typeNode, bool allowGeneric)
    {
        var suffixes = 0;
        while (true)
        {
            CheckSuffixCount(parser, ++suffixes);

            if (iterator.IsMatch(TokenType.Star))
            {
                iterator.NextToken();
                typeNode = new PointerTypeName(typeNode, PointerKind.Transient);
            }
            else if (iterator.IsMatch(TokenType.Ampersand))
            {
                iterator.NextToken();
                typeNode = new PointerTypeName(typeNode, PointerKind.Reference);
            }
            else if (iterator.IsMatch(TokenType.OpenSquare)
                     && iterator.Peek(1).Type is TokenType.CloseSquare or TokenType.Comma)
            {
                typeNode = ParseArrayType(iterator, typeNode);
            }
            else if (allowGeneric && iterator.IsMatch(TokenType.LessThan))
            {
                typeNode = ParseGenericType(iterator, parser, typeNode);
                allowGeneric = false;
            }
            else
            {
                break;
            }
        }

        return typeNode;
    }

    // Each suffix such as `*` or `[]` wraps the type once more, and the type is printed and compared recursively.
    private static void CheckSuffixCount(Parser parser, int suffixes)
    {
        if (suffixes > parser.MaxDepth)
            throw new NestingTooDeepException(parser.MaxDepth);
    }

    private static TypeName ParseGenericType(TokenIterator iterator, Parser parser, TypeName baseName)
    {
        var args = ParseGenericArguments(parser);

        if (baseName is QualifiedTypeName qualified)
        {
            var typeName = qualified.Type is SimpleTypeName simple ? simple.Name : qualified.Type.ToString();
            return new GenericTypeName(qualified.Namespace, typeName, args);
        }

        return new GenericTypeName(baseName.ToString(), args);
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