using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

public class VariableStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;

        var isMutable = false;
        TypeName? type = new NoTypeName();

        if (iterator.Current.Type == TokenType.Mutable)
        {
            isMutable = true;
            iterator.NextToken();
        }

        // A statement declares several names at once; a global or a field has one name, so the form is reported here
        // and read to the end to keep the rest of the declaration intact.
        if (iterator.IsMatch(TokenType.OpenParen))
        {
            parser.AddError("A destructuring declaration is only allowed in a function body");
            return DeconstructionStatementParser.Parse(iterator, parser);
        }

        var nameToken = ParsingHelpers.Name(iterator);

        if (iterator.Current.Type == TokenType.Colon)
        {
            iterator.NextToken();

            type = TypeNameParser.ParseUnion(parser);
        }

        AstNode initializer = new EmptyNode();
        if (iterator.Current.Type == TokenType.EqualsToken)
        {
            iterator.NextToken();

            // Incomplete input such as `let x = ;` has no expression, so the placeholder stays.
            initializer = Expression.Parse(parser) ?? new EmptyNode();
        }

        iterator.Match(TokenType.Semicolon);

        return new VariableStatement(nameToken.Text, type, initializer, isMutable);
    }
}