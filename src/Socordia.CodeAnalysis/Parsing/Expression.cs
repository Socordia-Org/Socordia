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

    public static AstNode Parse(Parser parser, ParsePointCollection parsePoints = null, int parentPrecedence = 0)
    {
        var startToken = parser.Iterator.Current;
        AstNode left = null;
        var preUnaryOperatorPrecedence = GetPreUnaryOperatorPrecedence(parser.Iterator.Current.Type);

        // `await` binds to a primary/member-access chain before any binary operator, so `await Foo.Bar() + 1`
        // awaits the call and then adds one.
        if (parser.Iterator.Current.Type == TokenType.Await)
        {
            var awaitToken = parser.Iterator.NextToken();
            var operand = Parse(parser, parsePoints, (int)BinaryOpPrecedences.Hat);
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

                var operand = Parse(parser, parsePoints, preUnaryOperatorPrecedence + 1);

                // Incomplete input such as `!` has no operand, so there is no expression to build.
                if (operand is null)
                {
                    return null;
                }

                left = new UnaryOperatorExpression(operatorToken.Text, operand, UnaryOperatorKind.Prefix);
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
                if (IsPostUnary(parser.Iterator.Current.Type) && left is not null)
                {
                    var unaryOperatorToken = parser.Iterator.NextToken();

                    left = new UnaryOperatorExpression(unaryOperatorToken.Text, left, UnaryOperatorKind.Suffix);
                }
            }
        }

        while (true)
        {
            var precedence = GetBinaryOperatorPrecedence(parser.Iterator.Current.Type);
            if (precedence == 0 || precedence <= parentPrecedence)
            {
                break;
            }

            var operatorToken = parser.Iterator.NextToken();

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

            var right = Parse(parser, parsePoints, precedence);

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
                if (IsPostUnary(parser.Iterator.Current.Type))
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