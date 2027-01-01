using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// Reads a mixin reference of an `includes` clause, such as `Equality`, `Serialize(ignore_fields: true)` or
// `Boxed<i32>`.
public sealed class MixinReferenceParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Match(TokenType.Identifier);
        var typeArguments = new List<TypeName>();
        if (iterator.IsMatch(TokenType.LessThan))
        {
            typeArguments = TypeNameParser.ParseGenericArguments(parser);
        }

        var arguments = new List<MixinArgument>();

        if (iterator.ConsumeIfMatch(TokenType.OpenParen))
        {
            while (!iterator.IsMatch(TokenType.CloseParen) && !iterator.IsMatch(TokenType.EOF))
            {
                string? argumentName = null;

                // `name: value` names the argument, `value` passes it by position.
                if (iterator.IsMatch(TokenType.Identifier) && iterator.Peek(1).Type == TokenType.Colon)
                {
                    argumentName = iterator.NextToken().Text;
                    iterator.NextToken();
                }

                // An unfinished list such as `Name(` has no value to read.
                if ((TryParseGenericType(parser) ?? ModifierParser.ParseValue(parser)) is not { } value)
                    break;

                arguments.Add(new MixinArgument(argumentName, value));

                if (!iterator.ConsumeIfMatch(TokenType.Comma))
                    break;
            }

            iterator.Match(TokenType.CloseParen);
        }

        return new MixinReference(nameToken.Text, arguments, typeArguments)
        {
            Span = (nameToken.Start, iterator.Prev.End)
        };
    }

    // A value such as `List<i32>` names a generic type, which an expression would read as a comparison. Null, with
    // nothing consumed, when no generic type stands as the whole argument.
    private static TypeName? TryParseGenericType(Parser parser)
    {
        var iterator = parser.Iterator;
        var offset = 0;

        while (iterator.Peek(offset).Type == TokenType.Identifier && iterator.Peek(offset + 1).Type == TokenType.Dot)
            offset += 2;

        if (iterator.Peek(offset).Type != TokenType.Identifier || iterator.Peek(offset + 1).Type != TokenType.LessThan)
            return null;

        var position = iterator.Position;
        var messages = iterator.Messages.Count;
        var parserMessages = parser.Messages.Count;
        var first = iterator.Current;

        var type = TypeNameParser.Parse(parser);

        if (iterator.Messages.Count != messages || parser.Messages.Count != parserMessages
                                                || !iterator.IsMatch(TokenType.Comma, TokenType.CloseParen))
        {
            iterator.Position = position;
            iterator.Messages.RemoveRange(messages, iterator.Messages.Count - messages);
            parser.Messages.RemoveRange(parserMessages, parser.Messages.Count - parserMessages);
            return null;
        }

        parser.RecordSpan(type, first);

        return type;
    }

    // The comma separated references of one `includes` clause. The list ends where no reference can start, so an
    // unfinished clause such as `includes ` keeps the declaration around it parseable.
    public static List<MixinReference> ParseList(Parser parser)
    {
        var references = new List<MixinReference>();

        while (parser.Iterator.IsMatch(TokenType.Identifier))
        {
            references.Add((MixinReference)Parse(parser.Iterator, parser));

            if (!parser.Iterator.ConsumeIfMatch(TokenType.Comma))
                break;
        }

        return references;
    }
}