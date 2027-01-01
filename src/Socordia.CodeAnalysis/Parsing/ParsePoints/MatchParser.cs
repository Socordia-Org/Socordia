using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints;

internal static class MatchParser
{
    public static AstNode ParseExpression(TokenIterator iterator, Parser parser)
    {
        var start = iterator.Prev;
        var subject = Expression.Parse(parser);
        iterator.Match(TokenType.OpenCurly);

        if (iterator.IsMatch(TokenType.Case) || iterator.IsMatch(TokenType.Default))
        {
            var cases = ParseStatementCases(iterator, parser);
            iterator.Match(TokenType.CloseCurly);
            return new MatchStatement(subject, cases) { Span = (start.Start, iterator.Prev.End) };
        }

        var arms = ParseExpressionArms(iterator, parser);
        iterator.Match(TokenType.CloseCurly);
        return new MatchExpression(subject, arms) { Span = (start.Start, iterator.Prev.End) };
    }

    // `match_node(<subject>) { <pattern> => <expression>, ... }`; the subject is a macro parameter, matched when
    // the typed macro is expanded.
    public static AstNode ParseNodeExpression(TokenIterator iterator, Parser parser)
    {
        var start = iterator.Current;
        iterator.Match(TokenType.Identifier);
        iterator.Match(TokenType.OpenParen);
        var subject = Expression.Parse(parser);
        iterator.Match(TokenType.CloseParen);
        iterator.Match(TokenType.OpenCurly);
        var arms = ParseExpressionArms(iterator, parser);
        iterator.Match(TokenType.CloseCurly);
        return new MatchNodeExpression(subject, arms) { Span = (start.Start, iterator.Prev.End) };
    }

    public static AstNode ParseStatement(TokenIterator iterator, Parser parser)
    {
        var start = iterator.Prev;
        var subject = Expression.Parse(parser);
        iterator.Match(TokenType.OpenCurly);

        if (iterator.IsMatch(TokenType.Case) || iterator.IsMatch(TokenType.Default))
        {
            var cases = ParseStatementCases(iterator, parser);
            iterator.Match(TokenType.CloseCurly);
            iterator.ConsumeIfMatch(TokenType.Semicolon);
            return new MatchStatement(subject, cases) { Span = (start.Start, iterator.Prev.End) };
        }

        var arms = ParseExpressionArms(iterator, parser);
        iterator.Match(TokenType.CloseCurly);
        iterator.ConsumeIfMatch(TokenType.Semicolon);
        return new MatchExpression(subject, arms) { Span = (start.Start, iterator.Prev.End) };
    }

    private static List<MatchArm> ParseExpressionArms(TokenIterator iterator, Parser parser)
    {
        var arms = new List<MatchArm>();

        while (!iterator.IsMatch(TokenType.CloseCurly) && !iterator.IsMatch(TokenType.EOF))
        {
            var armStart = iterator.Current;
            var pattern = PatternParser.Parse(iterator, parser);
            var guard = ParseGuard(iterator, parser);
            iterator.Match(TokenType.GoesTo);
            var body = Expression.ParseOrNull(parser);

            // An arm without an expression after `=>` has no body to hold, so it is reported instead of built.
            if (body is null)
            {
                parser.AddError("Expected an expression after '=>' in a match arm");
                break;
            }

            arms.Add(new MatchArm(pattern, guard, body) { Span = (armStart.Start, iterator.Prev.End) });

            if (!iterator.ConsumeIfMatch(TokenType.Comma))
            {
                break;
            }
        }

        return arms;
    }

    private static List<MatchArm> ParseStatementCases(TokenIterator iterator, Parser parser)
    {
        var cases = new List<MatchArm>();

        while (!iterator.IsMatch(TokenType.CloseCurly) && !iterator.IsMatch(TokenType.EOF))
        {
            var caseStart = iterator.Current;

            if (iterator.ConsumeIfMatch(TokenType.Default))
            {
                iterator.Match(TokenType.Colon);
                var body = Statement.ParseOneOrBlock(parser);
                cases.Add(new MatchArm(new AST.Patterns.DiscardPattern(), null, body, isDefault: true)
                {
                    Span = (caseStart.Start, iterator.Prev.End)
                });
                continue;
            }

            if (!iterator.ConsumeIfMatch(TokenType.Case))
            {
                parser.AddError("Expected 'case' or 'default' in a match statement");
                iterator.NextToken();
                continue;
            }

            var pattern = PatternParser.Parse(iterator, parser);
            var guard = ParseGuard(iterator, parser);
            iterator.Match(TokenType.Colon);
            var bodyStatement = Statement.ParseOneOrBlock(parser);

            if (bodyStatement is null)
            {
                parser.AddError("Expected a statement after ':' in a match case");
                break;
            }

            cases.Add(new MatchArm(pattern, guard, bodyStatement)
            {
                Span = (caseStart.Start, iterator.Prev.End)
            });
        }

        return cases;
    }

    private static AstNode? ParseGuard(TokenIterator iterator, Parser parser)
    {
        if (!iterator.ConsumeIfMatch(TokenType.When))
        {
            return null;
        }

        return Expression.Parse(parser);
    }
}
