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

                arguments.Add(new MixinArgument(argumentName, ModifierParser.ParseValue(parser)));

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