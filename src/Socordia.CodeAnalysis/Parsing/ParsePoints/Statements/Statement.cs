using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

public static class Statement
{
    public static Block ParseBlock(Parser parser)
    {
        var openCurlyToken = parser.Iterator.Match(TokenType.OpenCurly);

        var body = new List<AstNode>();
        parser.SkipDocComments();
        while (!parser.Iterator.IsMatch(TokenType.CloseCurly) && !parser.Iterator.IsMatch(TokenType.EOF))
        {
            var errorsBefore = parser.Messages.Count;
            body.Add(parser.InvokeStatementParsePoint());

            // A statement that failed is skipped to the next boundary, so its tokens do not give more errors.
            if (parser.Messages.Count > errorsBefore)
            {
                parser.SkipToRecoveryPoint();
            }

            parser.SkipDocComments();
        }

        parser.Iterator.Match(TokenType.CloseCurly);

        return new Block(body) { Span = (openCurlyToken.Start, parser.Iterator.Prev.End) };
    }

    public static Block ParseOneOrBlock(Parser parser)
    {
        if (parser.Iterator.IsMatch(TokenType.OpenCurly))
        {
            return ParseBlock(parser);
        }

        var node = parser.InvokeStatementParsePoint();

        // A single statement without braces is the body, so the block covers that statement.
        return new Block([node]) { Span = node.Span };
    }
}