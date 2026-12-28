using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

namespace Socordia.CodeAnalysis.Core;

internal static class ParsingHelpers
{
    // A name where a declaration expects one: `x`, or `$x` for a value a mixin fills in. The `$` stays in the text,
    // because the expander replaces `$name` in the source of the mixin before the declaration is used.
    public static Token Name(TokenIterator iterator, bool allowArguments = true)
    {
        if (!iterator.IsMatch(TokenType.Dollar))
        {
            return iterator.Match(TokenType.Identifier);
        }

        return Placeholder(iterator, allowArguments);
    }

    // The same for a place that accepts any token as the name, such as a macro named like the keyword `set`. Only the
    // `$` is read differently; everything else stays the token that follows.
    public static Token AnyName(TokenIterator iterator, bool allowArguments = true) =>
        iterator.IsMatch(TokenType.Dollar) ? Placeholder(iterator, allowArguments) : iterator.NextToken();

    private static Token Placeholder(TokenIterator iterator, bool allowArguments)
    {
        var dollar = iterator.NextToken();
        var identifier = iterator.Match(TokenType.Identifier);
        var text = "$" + identifier.Text;
        var end = identifier.End;

        // Name positions accept transforms and `$gensym(...)` as part of the name: `prop $field|pascal: string`.
        while (true)
        {
            if (iterator.IsMatch(TokenType.Pipe) && iterator.Peek(1).Type == TokenType.Identifier)
            {
                iterator.NextToken();
                var transform = iterator.NextToken();
                text += "|" + transform.Text;
                end = transform.End;

                if (iterator.IsMatch(TokenType.OpenParen))
                    end = AppendBalanced(iterator, text, out text);
                continue;
            }

            // A `(` after a declaration name is its parameter list, not an argument of the placeholder.
            if (allowArguments && iterator.IsMatch(TokenType.OpenParen))
            {
                end = AppendBalanced(iterator, text, out text);
                continue;
            }

            break;
        }

        return new Token(TokenType.Identifier, text, dollar.Start, end, dollar.Line, dollar.Column);
    }

    private static int AppendBalanced(TokenIterator iterator, string current, out string text)
    {
        var builder = new System.Text.StringBuilder(current);
        var depth = 0;
        Token last = default;

        do
        {
            var token = iterator.NextToken();
            builder.Append(token.Text);
            last = token;

            if (token.Type is TokenType.OpenParen or TokenType.OpenSquare or TokenType.OpenCurly)
                depth++;
            else if (token.Type is TokenType.CloseParen or TokenType.CloseSquare or TokenType.CloseCurly)
                depth--;
        }
        while (depth > 0 && !iterator.IsMatch(TokenType.EOF));

        text = builder.ToString();
        return last.End;
    }

    public static List<T> ParseDeclarationMembers<T>(Parser parser)
        where T : AstNode
    {
        if (parser.Iterator.ConsumeIfMatch(TokenType.Semicolon))
        {
            return [];
        }

        parser.Iterator.Match(TokenType.OpenCurly);
        var members = new List<T>();
        while (!parser.Iterator.IsMatch(TokenType.CloseCurly) && !parser.Iterator.IsMatch(TokenType.EOF))
        {
            parser.SkipDanglingDocComment();
            if (parser.Iterator.IsMatch(TokenType.CloseCurly))
            {
                break;
            }

            members.Add((T)TypeMemberParser.Parse(parser.Iterator, parser));
        }

        parser.Iterator.Match(TokenType.CloseCurly);

        return members;
    }

    public static List<TNode> ParseSeperated<T, TNode>(
        Parser parser,
        TokenType terminator,
        TokenType seperator = TokenType.Comma, bool consumeTerminator = true)
        where T : IParsePoint
        where TNode : AstNode
    {
        if (parser.Iterator.IsMatch(terminator))
        {
            parser.Iterator.Match(terminator);
            return [];
        }

        var list = new List<TNode>();
        do
        {
            var startToken = parser.Iterator.Current;
            var item = (TNode)T.Parse(parser.Iterator, parser);
            parser.RecordSpan(item, startToken);

            list.Add(item);

            if (parser.Iterator.IsMatch(seperator) && parser.Iterator.Peek(1).Type == terminator)
            {
                parser.AddError("Trailing comma is forbidden");
                parser.Iterator.Match(seperator);
            }
        } while (parser.Iterator.ConsumeIfMatch(seperator));

        if (consumeTerminator)
        {
            parser.Iterator.Match(terminator);
        }

        return list;
    }

    public static List<TResult> ParseSeperated<TResult>(
        Parser parser,
        TokenType terminator,
        Func<Parser, TResult> builder,
        TokenType seperator = TokenType.Comma, bool consumeTerminator = true)
        where TResult : AstNode
    {
        if (parser.Iterator.IsMatch(terminator))
        {
            parser.Iterator.Match(terminator);
            return [];
        }

        var list = new List<TResult>();
        do
        {
            var startToken = parser.Iterator.Current;
            var item = builder(parser);
            parser.RecordSpan(item, startToken);

            list.Add(item);

            if (parser.Iterator.IsMatch(seperator) && parser.Iterator.Peek(1).Type == terminator)
            {
                parser.AddError("Trailing comma is forbidden");
                parser.Iterator.Match(seperator);
            }
        } while (parser.Iterator.ConsumeIfMatch(seperator));

        if (consumeTerminator)
        {
            parser.Iterator.Match(terminator);
        }

        return list;
    }

    public static List<AstNode> ParseUntil<T>(Parser parser, TokenType terminator)
        where T : IParsePoint
    {
        var members = new List<AstNode>();
        while (parser.Iterator.Current.Type != terminator)
        {
            members.Add(T.Parse(parser.Iterator, parser));
        }

        parser.Iterator.Match(terminator);

        return members;
    }
}