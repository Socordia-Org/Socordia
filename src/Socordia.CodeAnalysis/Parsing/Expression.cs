using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Core;
using Socordia.CodeAnalysis.Core.Attributes;
using Socordia.CodeAnalysis.Parsing.ParsePoints;
using Socordia.CodeAnalysis.Parsing.Precedences;
using System.Reflection;

namespace Socordia.CodeAnalysis.Parsing;

public static class Expression
{
    public static readonly Dictionary<TokenType, int> BinaryOperators = new();
    public static readonly Dictionary<TokenType, int> PostUnaryOperators = new();
    public static readonly Dictionary<TokenType, int> PreUnaryOperators = new();

    static Expression()
    {
        var typeValues = (TokenType[])Enum.GetValues(typeof(TokenType));

        foreach (var op in typeValues)
        {
            var attributes = op.GetType().GetField(Enum.GetName(op)!).GetCustomAttributes<OperatorInfoAttribute>(true);

            foreach (var attribute in attributes)
            {
                if (attribute.IsUnary)
                {
                    if (attribute.IsPostUnary)
                    {
                        PostUnaryOperators.Add(op, attribute.Precedence);
                    }
                    else
                    {
                        PreUnaryOperators.Add(op, attribute.Precedence);
                    }
                }
                else
                {
                    BinaryOperators.Add(op, attribute.Precedence);
                }
            }
        }
    }

    public static int GetBinaryOperatorPrecedence(TokenType kind)
    {
        return BinaryOperators.GetValueOrDefault(kind);
    }

    // A missing expression is an empty node, so a declaration or statement built around it stays a valid tree.
    public static AstNode Parse(Parser parser, ParsePointCollection parsePoints = null, int parentPrecedence = 0) =>
        ParseOrNull(parser, parsePoints, parentPrecedence) ?? new EmptyNode();

    // Null when no expression stands here, for callers that try a parse or stop a list.
    public static AstNode? ParseOrNull(Parser parser, ParsePointCollection parsePoints = null, int parentPrecedence = 0)
    {
        using var nesting = parser.Nest();
        var startToken = parser.Iterator.Current;
        AstNode left = null;
        var preUnaryOperatorPrecedence = GetPreUnaryOperatorPrecedence(parser.Iterator.Current.Type);

        // `await` binds to a primary/member-access chain before any binary operator, so `await Foo.Bar() + 1`
        // awaits the call and then adds one.
        if (parser.Iterator.Current.Type == TokenType.Await)
        {
            var awaitToken = parser.Iterator.NextToken();
            var operand = ParseOrNull(parser, parsePoints, (int)BinaryOpPrecedences.Hat);
            if (operand is null)
            {
                return null;
            }

            left = new AwaitExpression(operand) { Span = (awaitToken.Start, parser.Iterator.Prev.End) };
        }
        else if (preUnaryOperatorPrecedence != 0 && preUnaryOperatorPrecedence >= parentPrecedence && IsPreUnary(parser.Iterator.Current.Type))
        {
            if (IsPreUnary(parser.Iterator.Current.Type))
            {
                var operatorToken = parser.Iterator.NextToken();

                if (operatorToken.Type == TokenType.Minus && parser.ParseSignedMinimum() is { } minimum)
                {
                    minimum.Span = (operatorToken.Start, parser.Iterator.Prev.End);
                    left = minimum;
                }
                else
                {
                    // A prefix operator directly after another one of the same level is its operand, as in `!!value`. Any
                    // other operand binds tighter than the operator, as before.
                    var operandPrecedence = IsPreUnary(parser.Iterator.Current.Type)
                        && GetPreUnaryOperatorPrecedence(parser.Iterator.Current.Type) == preUnaryOperatorPrecedence
                            ? preUnaryOperatorPrecedence
                            : preUnaryOperatorPrecedence + 1;

                    var operand = ParseOrNull(parser, parsePoints, operandPrecedence);

                    // Incomplete input such as `!` has no operand, so there is no expression to build.
                    if (operand is null)
                    {
                        return null;
                    }

                    left = new UnaryOperatorExpression(operatorToken.Text, operand, UnaryOperatorKind.Prefix);
                }
            }
        }
        else
        {
            left = parser.ParsePrimary();

            // A call on the result of a call, such as `make()(2, 3)`: the parenthesised arguments invoke the value
            // that the call returned. Each further `(...)` invokes the result of the one before.
            while (left is CallExpression && parser.Iterator.IsMatch(TokenType.OpenParen))
            {
                var callToken = parser.Iterator.NextToken();
                var arguments = ParseList(parser, TokenType.CloseParen);

                left = new InvokeExpression(left, arguments) { Span = (left.Span?.Start ?? callToken.Start, parser.Iterator.Prev.End) };
            }

            //parsing postunarys for: hello?;
            var postUnaryOperatorPrecedence = GetPostUnaryOperatorPrecedence(parser.Iterator.Current.Type);

            if (postUnaryOperatorPrecedence != 0 && postUnaryOperatorPrecedence >= parentPrecedence)
            {
                if (IsPostUnary(parser.Iterator.Current.Type) && left is not null && !IsTernaryAhead(parser, parsePoints)
                    && !IsBinaryPercent(parser, parsePoints))
                {
                    var unaryOperatorToken = parser.Iterator.NextToken();

                    left = new UnaryOperatorExpression(unaryOperatorToken.Text, left, UnaryOperatorKind.Suffix);
                }
            }
        }

        while (true)
        {
            // `?` is also the postfix operator of `hello?`, so it is a ternary only when a value and a `:` follow.
            // Otherwise the position is restored and the postfix handling below takes it.
            if (left is not null && parser.Iterator.Current.Type == TokenType.Questionmark
                && parentPrecedence == 0 && IsTernaryAhead(parser, parsePoints))
            {
                left = ParseTernary(parser, parsePoints, left, startToken);
                continue;
            }

            // `<<` and `>>` are two touching tokens. They are joined here, where an operator is expected, so a type such
            // as `List<List<i32>>` still closes with two single `>`.
            var shift = ShiftAt(parser);
            var precedence = shift is not null
                ? (int)BinaryOpPrecedences.Shift
                : GetBinaryOperatorPrecedence(parser.Iterator.Current.Type);
            if (precedence == 0 || precedence <= parentPrecedence)
            {
                break;
            }

            var operatorToken = parser.Iterator.NextToken();

            if (shift is not null)
            {
                var count = ParseShiftOperand(parser, parsePoints, precedence, shift);
                if (count is null || left is null)
                {
                    break;
                }

                left = new BinaryOperatorExpression(shift, left, count);
                left.Span = (startToken.Start, parser.Iterator.Prev.End);
                continue;
            }

            // The right side of `as` is a type, not an expression.
            if (operatorToken.Type == TokenType.As)
            {
                var castType = TypeNameParser.Parse(parser);

                if (left is not null && castType is not null)
                {
                    left = new CastExpression(left, castType);
                }

                continue;
            }

            // The right side of `is` is a pattern, not an expression.
            if (operatorToken.Type == TokenType.Is)
            {
                var pattern = PatternParser.Parse(parser.Iterator, parser);

                if (left is not null)
                {
                    left = new IsPatternExpression(left, pattern);
                    left.Span = (startToken.Start, parser.Iterator.Prev.End);
                }

                continue;
            }

            var right = ParseOrNull(parser, parsePoints, precedence);

            // Incomplete input such as `a +` or `A::` has no right operand; keep what was parsed so far.
            if (right is null || left is null)
            {
                break;
            }

            left = new BinaryOperatorExpression(operatorToken.Text, left, right);
            left.Span = (startToken.Start, parser.Iterator.Prev.End);

            // parsing postunary for: Hello::new()? = false;
            var postUnaryOperatorPrecedence = GetPostUnaryOperatorPrecedence(parser.Iterator.Current.Type);

            if (postUnaryOperatorPrecedence != 0 && postUnaryOperatorPrecedence >= parentPrecedence)
            {
                if (IsPostUnary(parser.Iterator.Current.Type) && !IsTernaryAhead(parser, parsePoints)
                    && !IsBinaryPercent(parser, parsePoints))
                {
                    var unaryOperatorToken = parser.Iterator.NextToken();

                    left = new UnaryOperatorExpression(unaryOperatorToken.Text, left, UnaryOperatorKind.Suffix);
                }
            }
        }

        if (left is not null && left.Span is null)
        {
            left.Span = (startToken.Start, parser.Iterator.Prev.End);
        }

        return left;
    }

    // True when the `?` at the current position starts a ternary. Only the two branches are parsed, and nothing is built,
    // so no node takes ownership of a condition that the real parse then adds again. The position is restored.
    private static bool IsTernaryAhead(Parser parser, ParsePointCollection parsePoints)
    {
        if (parser.Iterator.Current.Type != TokenType.Questionmark)
        {
            return false;
        }

        var start = parser.Iterator.Position;
        var messageCount = parser.Messages.Count;
        var iteratorMessageCount = parser.Iterator.Messages.Count;
        parser.Iterator.NextToken();

        var isTernary = ParseOrNull(parser, parsePoints, (int)BinaryOpPrecedences.Ternary) is not null
                        && parser.Iterator.Current.Type == TokenType.Colon;

        if (isTernary)
        {
            parser.Iterator.NextToken();
            isTernary = ParseOrNull(parser, parsePoints, (int)BinaryOpPrecedences.Ternary) is not null;
        }

        // The lookahead's diagnostics belong to a parse that is not taken, so they are dropped with it.
        parser.Messages.RemoveRange(messageCount, parser.Messages.Count - messageCount);
        parser.Iterator.Messages.RemoveRange(iteratorMessageCount, parser.Iterator.Messages.Count - iteratorMessageCount);
        parser.Iterator.Position = start;

        return isTernary;
    }

    // `<<` or `>>` when the current token and the next one are the same angle bracket and touch, otherwise null.
    private static string? ShiftAt(Parser parser)
    {
        var current = parser.Iterator.Current;

        if (current.Type is not (TokenType.LessThan or TokenType.GreaterThan))
        {
            return null;
        }

        var next = parser.Iterator.Peek(1);

        return next.Type == current.Type && next.Start == current.End
            ? current.Type == TokenType.LessThan ? "<<" : ">>"
            : null;
    }

    // Consumes the second angle bracket of a shift and parses the right operand.
    private static AstNode? ParseShiftOperand(Parser parser, ParsePointCollection parsePoints, int precedence,
        string shift)
    {
        parser.Iterator.NextToken();

        return ParseOrNull(parser, parsePoints, precedence);
    }

    // `%` is the postfix percentage of `50%` and the modulo of `a % b`. It is the modulo when a value follows it, so
    // `x % 2 == 0` reads `x` modulo `2`. Only the operand is parsed, nothing is built, and the position is restored.
    private static bool IsBinaryPercent(Parser parser, ParsePointCollection parsePoints)
    {
        if (parser.Iterator.Current.Type != TokenType.Percent)
        {
            return false;
        }

        var start = parser.Iterator.Position;
        var messageCount = parser.Messages.Count;
        var iteratorMessageCount = parser.Iterator.Messages.Count;
        parser.Iterator.NextToken();

        var hasOperand = ParseOrNull(parser, parsePoints, (int)BinaryOpPrecedences.Percent) is not null;

        // A speculative parse must not leave the diagnostics of the operand it may not use, as in `50%;`.
        parser.Messages.RemoveRange(messageCount, parser.Messages.Count - messageCount);
        parser.Iterator.Messages.RemoveRange(iteratorMessageCount, parser.Iterator.Messages.Count - iteratorMessageCount);
        parser.Iterator.Position = start;

        return hasOperand;
    }

    // Parses `? whenTrue : whenFalse` after the condition, once IsTernaryAhead has confirmed the form.
    private static AstNode ParseTernary(Parser parser, ParsePointCollection parsePoints, AstNode condition,
        Token startToken)
    {
        parser.Iterator.NextToken();

        var whenTrue = ParseOrNull(parser, parsePoints, (int)BinaryOpPrecedences.Ternary);
        parser.Iterator.NextToken();
        var whenFalse = ParseOrNull(parser, parsePoints, (int)BinaryOpPrecedences.Ternary);

        var ternary = new TernaryExpression(condition, whenTrue, whenFalse);
        ternary.Span = (startToken.Start, parser.Iterator.Prev.End);

        return ternary;
    }

    public static List<AstNode> ParseList(Parser parser, TokenType terminator, bool consumeTerminator = true)
    {
        return ParsingHelpers.ParseSeperated<ExpressionParser, AstNode>(parser, terminator,
            consumeTerminator: consumeTerminator);
    }

    private static int GetPreUnaryOperatorPrecedence(TokenType kind)
    {
        return PreUnaryOperators.GetValueOrDefault(kind);
    }

    private static int GetPostUnaryOperatorPrecedence(TokenType kind)
    {
        return PostUnaryOperators.GetValueOrDefault(kind);
    }

    // `$` is a placeholder inside quotations, parsed as a primary (see ParsePlaceholder), not a prefix operator.
    private static bool IsPreUnary(TokenType kind)
    {
        return kind != TokenType.Dollar && PreUnaryOperators.ContainsKey(kind);
    }

    private static bool IsPostUnary(TokenType kind)
    {
        return PostUnaryOperators.ContainsKey(kind);
    }

    private class ExpressionParser : IParsePoint
    {
        public static AstNode Parse(TokenIterator iterator, Parser parser)
        {
            return Expression.Parse(parser);
        }
    }
}