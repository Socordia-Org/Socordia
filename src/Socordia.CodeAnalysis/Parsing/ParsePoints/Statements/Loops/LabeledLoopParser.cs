using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements.Loops;

// name: while (...) { ... }, name: do { ... } while (...);, or name: for ... . The label is stored on the loop.
public sealed class LabeledLoopParser : IParsePoint
{
    // True when the current tokens are an identifier, a colon, and a loop keyword.
    public static bool IsLabel(TokenIterator iterator)
    {
        return iterator.Current.Type == TokenType.Identifier
            && iterator.Peek(1).Type == TokenType.Colon
            && iterator.Peek(2).Type is TokenType.While or TokenType.Do or TokenType.For;
    }

    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var label = iterator.Match(TokenType.Identifier).Text;
        iterator.Match(TokenType.Colon);

        var keyword = iterator.Current.Type;
        iterator.NextToken();

        var loop = keyword switch
        {
            TokenType.While => WhileStatementParser.Parse(iterator, parser),
            TokenType.Do => DoWhileStatementParser.Parse(iterator, parser),
            _ => ForStatement.Parse(iterator, parser)
        };

        switch (loop)
        {
            case WhileStatement w: w.Label = label; break;
            case DoWhileStatement d: d.Label = label; break;
            case Socordia.CodeAnalysis.AST.Statements.Loops.ForStatement f: f.Label = label; break;
        }

        return loop;
    }
}