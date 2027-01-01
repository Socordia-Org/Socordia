using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

public sealed class ImportStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        //import <identifier>
        //import <identifier>.<identifier>
        //import <identifier>.<identifier>.*
        var wildcard = IsWildcard(iterator);
        AstNode? path = wildcard ? ParsePath(iterator) : Expression.ParseOrNull(parser);

        // Incomplete input such as `import` alone has no path, so there is no import to build.
        if (path is null)
        {
            return null;
        }

        var tree = new ImportStatement(path, wildcard);

        iterator.Match(TokenType.Semicolon);

        return tree;
    }

    // `Path.*;` is read here rather than as an expression, because the star belongs to the import. The lexer already
    // joins `.*` into one token, and the lookahead walks the dotted name up to it.
    private static bool IsWildcard(TokenIterator iterator)
    {
        var offset = 0;

        while (true)
        {
            if (iterator.Peek(offset).Type != TokenType.Identifier)
                return false;

            offset++;

            var next = iterator.Peek(offset).Type;

            if (next == TokenType.DotAsterisk)
                return iterator.Peek(offset + 1).Type == TokenType.Semicolon;

            if (next != TokenType.Dot)
                return false;

            offset++;
        }
    }

    private static AstNode ParsePath(TokenIterator iterator)
    {
        AstNode path = new Identifier(iterator.Match(TokenType.Identifier).Text);

        while (iterator.IsMatch(TokenType.Dot) && iterator.Peek(1).Type == TokenType.Identifier)
        {
            iterator.NextToken();
            path = new BinaryOperatorExpression(".", path, new Identifier(iterator.Match(TokenType.Identifier).Text));
        }

        iterator.Match(TokenType.DotAsterisk);

        return path;
    }
}