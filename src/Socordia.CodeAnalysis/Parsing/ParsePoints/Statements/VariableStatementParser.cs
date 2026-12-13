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

        var nameToken = ParsingHelpers.Name(iterator);

        if (iterator.Current.Type == TokenType.Colon)
        {
            iterator.NextToken();

            type = TypeNameParser.Parse(parser);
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