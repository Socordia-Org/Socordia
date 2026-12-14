using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

// `let (x, y) = p;` - the names in the parentheses receive the values the instance hands out, in that order. The
// initializer is read the same way as the one of a plain declaration.
public class DeconstructionStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var isMutable = iterator.ConsumeIfMatch(TokenType.Mutable);

        var names = ReadNames(iterator, parser);

        if (names.Count < 2)
        {
            parser.AddError("A destructuring declaration needs at least two names");
        }

        // The type is the one of the instance, so writing it down would only repeat what the initializer already says.
        if (iterator.IsMatch(TokenType.Colon))
        {
            iterator.NextToken();
            _ = TypeNameParser.Parse(parser);
            parser.AddError("A destructuring declaration cannot have a type");
        }

        AstNode initializer = new EmptyNode();
        if (iterator.Current.Type == TokenType.EqualsToken)
        {
            iterator.NextToken();

            // Incomplete input such as `let (x, y) = ;` has no expression, so the placeholder stays.
            initializer = Expression.Parse(parser) ?? new EmptyNode();
        }

        iterator.Match(TokenType.Semicolon);

        return new DeconstructionStatement(names, initializer, isMutable);
    }

    private static List<Identifier> ReadNames(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.OpenParen);

        List<Identifier> names = [];
        while (true)
        {
            var nameToken = ParsingHelpers.Name(iterator);
            var name = new Identifier(nameToken.Text);
            parser.RecordSpan(name, nameToken);
            names.Add(name);

            if (!iterator.IsMatch(TokenType.Comma))
            {
                break;
            }

            if (iterator.Peek(1).Type == TokenType.CloseParen)
            {
                parser.AddError("Trailing comma is forbidden");
                iterator.NextToken();
                break;
            }

            iterator.NextToken();
        }

        iterator.Match(TokenType.CloseParen);

        return names;
    }
}
