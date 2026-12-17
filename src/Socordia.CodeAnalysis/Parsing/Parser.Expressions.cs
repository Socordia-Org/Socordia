using Cilica.AsmIO;
using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.Parsing.ParsePoints;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;
using LiteralNode = Socordia.CodeAnalysis.AST.Literals.LiteralNode;

namespace Socordia.CodeAnalysis.Parsing;

public sealed partial class Parser
{
    private readonly Dictionary<string, PrimType> _literals = new()
    {
        { "ub", PrimType.Byte },
        { "us", PrimType.UInt16 },
        { "u", PrimType.UInt32 },
        { "ui", PrimType.UInt32 },
        { "ul", PrimType.UInt64 },
        { "b", PrimType.SByte },
        { "s", PrimType.Int16 },
        { "l", PrimType.Int64 },
        { "f", PrimType.Single },
        { "d", PrimType.Double }
    };

    public void AddError(string message, TextFilePosition range)
    {
        Messages.Add(Message.Error(message, range));
    }

    public void AddError(string message)
    {
        Messages.Add(Message.Error(message,
            Document.SafePosition(Iterator.Position, Iterator.Current.Text.Length,
                Iterator.Current.Line, Iterator.Current.Column)));
    }

    public Identifier ParseIdentifier()
    {
        var id = Iterator.Match(TokenType.Identifier);

        return new Identifier(id.Text) { Span = (id.Start, id.End) };
    }

    internal AstNode? ParsePrimary(ParsePointCollection? parsePoints = null)
    {
        parsePoints ??= ExpressionParsePoints;
        var startToken = Iterator.Current;

        var node = Iterator.Current.Type switch
        {
            TokenType.StringLiteral => ParseString(),
            TokenType.CharLiteral => ParseChar(),
            TokenType.Number => ParseNumber(),
            TokenType.HexNumber => ParseHexNumber(),
            TokenType.BinNumber => ParseBinNumber(),
            TokenType.TrueLiteral => ParseBooleanLiteral(true),
            TokenType.FalseLiteral => ParseBooleanLiteral(false),
            TokenType.OpenSquare => ParseArrayLiteral(),
            TokenType.Hash => ParseMacroCall(),
            TokenType.Dollar => ParsePlaceholder(),
            TokenType.LessThan when Iterator.Peek(1).Type == TokenType.OpenSquare => ParseQuasiQuote(),
            TokenType.Super => ParseSuper(),
            TokenType.Self => ParseSelf(),
            TokenType.OpenParen when LambdaExpressionParser.IsLambdaStart(Iterator) => ParseLambda(isStatic: false),
            TokenType.Static when Iterator.Peek(1).Type == TokenType.OpenParen => ParseStaticLambda(),
            _ => InvokeExpressionParsePoint(parsePoints)
        };

        // A primary built by a parse point has no position of its own, so it takes the text it was read from. Without
        // one the editor has to search the enclosing span for the name, and that search can land on another occurrence.
        if (node is not null && node.Span is null && Iterator.Prev.End >= startToken.Start)
            node.Span = (startToken.Start, Iterator.Prev.End);

        return node;
    }

    private AstNode ParseLambda(bool isStatic)
    {
        return LambdaExpressionParser.Parse(Iterator, this, isStatic);
    }

    private AstNode ParseStaticLambda()
    {
        Iterator.Match(TokenType.Static);

        return ParseLambda(isStatic: true);
    }

    private AstNode ParseSuper()
    {
        var token = Iterator.Match(TokenType.Super);

        return new SuperExpression { Span = (token.Start, token.End) };
    }

    private AstNode ParseSelf()
    {
        var token = Iterator.Match(TokenType.Self);

        return new SelfExpression { Span = (token.Start, token.End) };
    }

    // $name: a placeholder that is replaced during macro expansion.
    private AstNode ParsePlaceholder()
    {
        Iterator.Match(TokenType.Dollar);

        var name = ParseIdentifier();

        // `$fields { … }` and `$fields(", ") { … }` stand for a repetition that the mixin expander replaces. The block
        // is skipped here, because its content is not a statement of this document.
        SkipPlaceholderArguments();

        return new Placeholder(name);
    }

    // Consumes the optional `(", ")` separator and the `{ … }` block of a placeholder, without reading the block.
    // The mixin expander works on the source text of the mixin, so only the surrounding declaration must stay
    // parseable. A `$`-placeholder without a block is a value, and nothing is consumed for it.
    public void SkipPlaceholderArguments()
    {
        if (Iterator.IsMatch(TokenType.OpenParen))
        {
            Iterator.NextToken();

            while (!Iterator.IsMatch(TokenType.CloseParen) && !Iterator.IsMatch(TokenType.EOF))
                Iterator.NextToken();

            Iterator.Match(TokenType.CloseParen);
        }

        if (!Iterator.IsMatch(TokenType.OpenCurly))
            return;

        var depth = 0;

        do
        {
            if (Iterator.IsMatch(TokenType.OpenCurly))
                depth++;
            else if (Iterator.IsMatch(TokenType.CloseCurly))
                depth--;

            Iterator.NextToken();
        }
        while (depth > 0 && !Iterator.IsMatch(TokenType.EOF));
    }

    // True when the tokens up to the closing `]>` hold no semicolon, so the rest is one expression.
    private bool IsBareExpressionBeforeClose()
    {
        for (var offset = 0; ; offset++)
        {
            var token = Iterator.Peek(offset);
            if (token.Type is TokenType.EOF or TokenType.Semicolon)
            {
                return false;
            }

            if (token.Type == TokenType.CloseSquare && Iterator.Peek(offset + 1).Type == TokenType.GreaterThan)
            {
                return true;
            }
        }
    }

    // <[ statements ]>: the body ends at a `]` directly followed by `>`.
    private AstNode ParseQuasiQuote()
    {
        Iterator.Match(TokenType.LessThan);
        var openToken = Iterator.Match(TokenType.OpenSquare);

        var body = new List<AstNode>();
        while (!(Iterator.IsMatch(TokenType.CloseSquare) && Iterator.Peek(1).Type == TokenType.GreaterThan)
               && !Iterator.IsMatch(TokenType.EOF))
        {
            // A bare expression right before `]>` needs no semicolon, as in `<[ $x.Length ]>`.
            if (IsBareExpressionBeforeClose())
            {
                body.Add(Expression.Parse(this));
                continue;
            }

            body.Add(InvokeStatementParsePoint());
        }

        var closeToken = Iterator.Match(TokenType.CloseSquare);
        Iterator.Match(TokenType.GreaterThan);

        // The source between the brackets is kept so macro expansion can parse a fresh copy of the template.
        var source = Document.Text.Substring(openToken.End, closeToken.Start - openToken.End);

        return new QuasiQuote(body, source);
    }

    // #name(args): the name is required, the argument list may be empty.
    // Each argument's source text is kept, so macro expansion can parse a fresh copy per use of a parameter.
    private AstNode ParseMacroCall()
    {
        Iterator.Match(TokenType.Hash);

        // The name may be a keyword such as `typeof`, since `#` already marks it as a macro.
        var nameToken = Iterator.Current;
        Iterator.NextToken();
        var name = new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) };

        var arguments = new List<AstNode>();
        var sources = new List<string>();
        if (Iterator.ConsumeIfMatch(TokenType.OpenParen))
        {
            while (!Iterator.IsMatch(TokenType.CloseParen) && !Iterator.IsMatch(TokenType.EOF))
            {
                var startToken = Iterator.Current;
                arguments.Add(Expression.Parse(this));
                var endToken = Iterator.Prev;
                sources.Add(Document.Text.Substring(startToken.Start, endToken.End - startToken.Start));

                if (!Iterator.ConsumeIfMatch(TokenType.Comma))
                {
                    break;
                }
            }

            Iterator.Match(TokenType.CloseParen);
        }

        // A trailing `{ ... }` is a block argument. Its source text is kept like an expression argument's.
        string? blockSource = null;
        if (Iterator.IsMatch(TokenType.OpenCurly))
        {
            var openToken = Iterator.Current;
            Statement.ParseBlock(this);
            var closeToken = Iterator.Prev;
            blockSource = Document.Text.Substring(openToken.Start + 1, closeToken.Start - openToken.Start - 1);
        }

        return new MacroCallExpression(name, arguments, sources, blockSource);
    }

    private AstNode ParseArrayLiteral()
    {
        Iterator.NextToken();

        var elements = Expression.ParseList(this, TokenType.CloseSquare);

        return SyntaxTree.ArrayInstantiation(elements);
    }

    private AstNode? InvokeExpressionParsePoint(ParsePointCollection parsePoints)
    {
        var token = Iterator.Current;
        var type = token.Type;

        if (parsePoints.TryGetValue(type, out var value))
        {
            Iterator.NextToken();

            return value(Iterator, this);
        }

        AddError("Unexpected Expression " + token);
        return null;
    }

    private AstNode? ParseBinNumber()
    {
        var valueToken = Iterator.NextToken().Text;

        // An integer literal without a suffix is an i32, the same as a decimal one.
        var success = NumberLiterals.TryParseInt(valueToken, 2, out int result);

        if (!success)
        {
            AddError($"'{valueToken}' is not a binary number that fits an i32");

            return null;
        }

        return new LiteralNode(result);
    }

    private AstNode ParseBooleanLiteral(bool value)
    {
        Iterator.NextToken();

        return new LiteralNode(value);
    }

    private AstNode ParseChar()
    {
        var text = Iterator.NextToken().Text;
        var unescaped = NumberLiterals.UnescapeCStyle(text);

        // A char literal holds exactly one character, such as 'a' or '\n'.
        if (unescaped.Length != 1)
        {
            AddError($"A char literal holds exactly one character: '{text}'");

            return new LiteralNode(default(char));
        }

        return new LiteralNode(unescaped[0]);
    }

    private AstNode? ParseHexNumber()
    {
        var valueToken = Iterator.NextToken();

        var parseSuccess = NumberLiterals.TryParseHex(valueToken.Text, out var result);

        if (!parseSuccess)
        {
            return null;
        }

        return new LiteralNode(result);
    }

    // The suffix names the type of the number: `1024us` is a `u16`, `1.5f` a `f32`. The literal takes that type
    // directly, so no conversion is needed later. A number that does not fit is reported, so a suffix never silently
    // changes the value.
    private AstNode? ApplySuffix(AstNode? node, PrimType type)
    {
        if (node is not LiteralNode literal)
        {
            return node;
        }

        try
        {
            var converted = literal.Value switch
            {
                int value => ToSuffixType(value, type),
                double value when type == PrimType.Single => (object)(float)value,
                double value => (object)value,
                _ => throw new FormatException()
            };

            return new LiteralNode(converted);
        }
        catch (Exception e) when (e is OverflowException or FormatException or InvalidCastException)
        {
            AddError($"The number does not fit '{type.Name}'");

            return null;
        }
    }

    // The value as the suffix's own .NET type. A checked conversion throws when the number does not fit, so it is
    // reported instead of wrapping around.
    private static object ToSuffixType(int value, PrimType type)
    {
        // Each arm is boxed on its own. Without the cast, C# finds one common numeric type for the arms, which turns
        // every value into a double and loses the suffix's type.
        return type switch
        {
            _ when type == PrimType.Byte => (object)checked((byte)value),
            _ when type == PrimType.SByte => (object)checked((sbyte)value),
            _ when type == PrimType.Int16 => (object)checked((short)value),
            _ when type == PrimType.UInt16 => (object)checked((ushort)value),
            _ when type == PrimType.Int32 => (object)checked(value),
            _ when type == PrimType.UInt32 => (object)checked((uint)value),
            _ when type == PrimType.Int64 => (object)(long)value,
            _ when type == PrimType.UInt64 => (object)checked((ulong)value),
            _ when type == PrimType.Single => (object)(float)value,
            _ when type == PrimType.Double => (object)(double)value,
            _ => throw new FormatException()
        };
    }

    // `1.5m` is read from the written digits with the invariant culture, so the value of the literal does not depend
    // on the machine that compiles it.
    private AstNode? AsDecimal(string text)
    {
        if (decimal.TryParse(text.Replace("_", string.Empty), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            return new LiteralNode(value);
        }

        AddError($"'{text}' is not a decimal number");

        return null;
    }

    private AstNode ParseNumber()
    {
        var token = Iterator.NextToken();
        var text = token.Text;

        AstNode? result;
        if (text.Contains('.'))
        {
            var value = NumberLiterals.ParseDouble(text);

            result = new LiteralNode(value);
        }
        else
        {
            var success = NumberLiterals.TryParseInt(text, 10, out int value);

            if (!success)
            {
                // A number without a suffix is an i32, so a larger one is reported instead of crashing the compile.
                AddError($"'{text}' does not fit an i32; add a suffix such as 'l' for a larger type");

                result = null;
            }
            else
            {
                result = new LiteralNode(value);
            }
        }

        // A suffix belongs to the number only when it is written directly behind it, as in `1024us`. A name after a
        // space is the next token of the surrounding expression, as in `for x in 1..3 total = total + x`.
        // The end of a token is the position behind its last character, so a suffix that follows directly starts there.
        if (Iterator.Current.Type == TokenType.Identifier && Iterator.Prev.End == Iterator.Current.Start)
        {
            var suffix = Iterator.Current.Text.ToLower();

            if (_literals.TryGetValue(suffix, out var literalType))
            {
                result = ApplySuffix(result, literalType);
            }
            else if (suffix == "m")
            {
                result = AsDecimal(token.Text);
            }
            else
            {
                AddError("Unknown Literal " + Iterator.Current.Text);

                result = null;
            }

            Iterator.NextToken();
        }

        if (Iterator.IsMatch(TokenType.LessThan))
        {
            Iterator.NextToken();

            var (units, operators) = UnitExpressionParser.Parse(Iterator);

            // The canonical name is what the type lookup uses; the written name keeps the case of a prefix for the
            // prefix automation (`kW` would otherwise read as `KW`, the same as `kW` and `MW`).
            result = SyntaxTree.Unit(result, ParsingUtils.CompositeUnitName(units, operators),
                ParsingUtils.WrittenUnitName(units, operators));

            Iterator.Match(TokenType.GreaterThan);
        }

        return result;
    }

    private AstNode ParseString()
    {
        var valueToken = Iterator.NextToken();

        var unescaped = NumberLiterals.UnescapeCStyle(valueToken.Text);

        return new LiteralNode(unescaped);
    }
}