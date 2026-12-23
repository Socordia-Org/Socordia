using Attribute = Socordia.CodeAnalysis.AST.Attribute;
using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints;

public sealed class AttributeParser
{
    public static Attribute Parse(TokenIterator iterator, Parser parser)
    {
        var atToken = iterator.Match(TokenType.At);

        var name = TypeNameParser.ParseAttributeName(parser);
        var args = new List<AstNode>();

        if (iterator.ConsumeIfMatch(TokenType.OpenParen))
        {
            args = Expression.ParseList(parser, TokenType.CloseParen);
        }

        var attribute = new Attribute(name, args);
        parser.RecordSpan(attribute, atToken);

        return attribute;
    }

    public static bool TryParse(Parser parser, out List<Attribute> node)
    {
        var attributes = new List<Attribute>();

        while (IsAttribute())
        {
            attributes.Add(Parse(parser.Iterator, parser));
        }

        node = attributes;

        return attributes.Count > 0;

        bool IsAttribute()
        {
            return parser.Iterator.IsMatch(TokenType.At) && parser.Iterator.Peek(1).Type == TokenType.Identifier;
        }
    }
}