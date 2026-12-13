using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// Reads a mixin reference of an `includes` clause, such as `Equality` or `Serialize(ignore_fields: true)`.
public sealed class MixinReferenceParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Match(TokenType.Identifier);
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

                arguments.Add(new MixinArgument(argumentName, Expression.Parse(parser)));

                if (!iterator.ConsumeIfMatch(TokenType.Comma))
                    break;
            }

            iterator.Match(TokenType.CloseParen);
        }

        return new MixinReference(nameToken.Text, arguments)
        {
            Span = (nameToken.Start, iterator.Prev.End)
        };
    }

    // The comma separated references of one `includes` clause.
    public static List<MixinReference> ParseList(Parser parser)
    {
        var references = new List<MixinReference>();

        do
        {
            references.Add((MixinReference)Parse(parser.Iterator, parser));
        } while (parser.Iterator.ConsumeIfMatch(TokenType.Comma));

        return references;
    }
}