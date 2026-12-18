using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements.Loops;

// await for x in sequence { ... }: a loop over an asynchronous sequence. It is the ordinary for loop, marked as an await
// loop, so the rest of the loop handling applies to it unchanged.
public sealed class AwaitForParser
{
    // True when the current tokens are `await` followed by `for`. Only a lookahead, so nothing is consumed.
    public static bool IsAwaitFor(TokenIterator iterator) =>
        iterator.Current.Type == TokenType.Await && iterator.Peek(1).Type == TokenType.For;

    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        // `await` and `for` are consumed here, so the loop parser starts at the loop variable as it does for `for`.
        iterator.Match(TokenType.Await);
        iterator.Match(TokenType.For);

        var loop = ForStatement.Parse(iterator, parser);

        if (loop is Socordia.CodeAnalysis.AST.Statements.Loops.ForStatement forLoop)
            forLoop.IsAwait = true;

        return loop;
    }
}
