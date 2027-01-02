using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class FunctionDefinitionParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;
        var signature = SignatureParser.Parse(parser);

        Block body = null;
        var isExpressionBody = false;
        (int Start, int End)? bodySpan = null;
        if (iterator.IsMatch(TokenType.OpenCurly))
        {
            var openToken = iterator.Current;
            body = Statement.ParseBlock(parser);
            bodySpan = (openToken.Start, iterator.Prev.End);
        }
        else if (iterator.ConsumeIfMatch(TokenType.Arrow) || iterator.ConsumeIfMatch(TokenType.GoesTo))
        {
            body = new Block([new ReturnStatement(Expression.Parse(parser))]);
            iterator.Match(TokenType.Semicolon);
            isExpressionBody = true;
        }
        else
        {
            // A signature ends with `;` and has no body. Whether that is allowed depends on the `extern` modifier, which
            // the collect listener checks, so the parser only accepts the form.
            iterator.Match(TokenType.Semicolon);
        }

        return new FunctionDefinition(signature, isExpressionBody, body) { BodySpan = bodySpan };
    }
}