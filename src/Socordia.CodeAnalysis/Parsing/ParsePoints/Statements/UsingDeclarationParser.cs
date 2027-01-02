using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

// `using let name = expression;` binds a disposable resource until the enclosing block exits.
public sealed class UsingDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        if (!iterator.ConsumeIfMatch(TokenType.Let))
        {
            parser.AddError("A using declaration requires `let`, as in `using let resource = open();`");
            while (!iterator.IsMatch(TokenType.Semicolon) && !iterator.IsMatch(TokenType.EOF))
                iterator.NextToken();

            if (iterator.ConsumeIfMatch(TokenType.Semicolon))
                return new EmptyNode();

            return new EmptyNode();
        }

        if (VariableStatementParser.Parse(iterator, parser) is not VariableStatement declaration)
            return new EmptyNode();

        declaration.MarkAsUsingDeclaration();
        return declaration;
    }
}
