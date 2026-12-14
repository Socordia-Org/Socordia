using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

// `let` starts either a plain declaration (`let x = 1;`) or a destructuring one (`let (x, y) = p;`). Only the
// statement position takes the second form: a member of a type is always a single name.
public class LetStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser) =>
        IsDeconstruction(iterator)
            ? DeconstructionStatementParser.Parse(iterator, parser)
            : VariableStatementParser.Parse(iterator, parser);

    // The optional `mut` stands before the parenthesis, so the lookahead has to step over it.
    private static bool IsDeconstruction(TokenIterator iterator) =>
        iterator.IsMatch(TokenType.OpenParen)
        || (iterator.IsMatch(TokenType.Mutable) && iterator.Peek(1).Type == TokenType.OpenParen);
}
