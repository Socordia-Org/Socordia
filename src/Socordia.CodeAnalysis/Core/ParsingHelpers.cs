using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

namespace Socordia.CodeAnalysis.Core;

internal static class ParsingHelpers
{
    // A name where a declaration expects one: `x`, or `$x` for a value a mixin fills in. The `$` stays in the text,
    // because the expander replaces `$name` in the source of the mixin before the declaration is used.
    public static Token Name(TokenIterator iterator)
    {
        if (!iterator.IsMatch(TokenType.Dollar))
        {
            return iterator.Match(TokenType.Identifier);
        }

        return Placeholder(iterator);
    }

    // The same for a place that accepts any token as the name, such as a macro named like the keyword `set`. Only the
    // `$` is read differently; everything else stays the token that follows.
    public static Token AnyName(TokenIterator iterator) =>
        iterator.IsMatch(TokenType.Dollar) ? Placeholder(iterator) : iterator.NextToken();

    private static Token Placeholder(TokenIterator iterator)
    {
        var dollar = iterator.NextToken();
        var identifier = iterator.Match(TokenType.Identifier);

        return new Token(TokenType.Identifier, "$" + identifier.Text, dollar.Start, identifier.End,
            dollar.Line, dollar.Column);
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