using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.Core.Attributes;
using System.Reflection;

namespace Socordia.CodeAnalysis.Parsing;

public sealed class TokenIterator
{
    private readonly TextFile _document;
    private readonly List<Token> _tokens;
    private const int MaxMessages = 10_000;

    public readonly List<Message> Messages = [];

    private readonly CancellationToken _cancellationToken;
    private readonly long _stepLimit;
    private long _steps;

    public TokenIterator(List<Token> tokens, TextFile document) : this(tokens, document, ParseOptions.Current)
    {
    }

    public TokenIterator(List<Token> tokens, TextFile document, ParseOptions options)
    {
        _tokens = MergeEmbeddedPlaceholders(tokens);
        _document = document;
        _cancellationToken = options.CancellationToken;
        _stepLimit = ((long)options.TokenBudget * _tokens.Count) + 10_000;
    }

    // A mixin names a local after the member it repeats for, such as `__array_$field`, `With$property` or `Get$name`.
    // The lexer reads the name, the `$` and `field`/`property`/`name` as three tokens; written without a space they are
    // one name, so the declaration around them parses.
    private static List<Token> MergeEmbeddedPlaceholders(List<Token> tokens)
    {
        List<Token>? merged = null;

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];

            if (token.Type == TokenType.Identifier && index + 2 < tokens.Count
                && tokens[index + 1] is { Type: TokenType.Dollar } dollar && dollar.Start == token.End
                && tokens[index + 2] is { Type: TokenType.Identifier } placeholder
                && placeholder.Text is "field" or "property" or "name" && placeholder.Start == dollar.End)
            {
                merged ??= [.. tokens.Take(index)];
                merged.Add(new Token(TokenType.Identifier, token.Text + "$" + placeholder.Text, token.Start,
                    placeholder.End, token.Line, token.Column));
                index += 2;
                continue;
            }

            merged?.Add(token);
        }

        return merged ?? tokens;
    }

    public Token Current => Peek(0);
    public int Position { get; set; }
    public Token Prev => Peek(-1);

    public static string GetTokenRepresentation(TokenType kind)
    {
        var field = kind.GetType().GetField(Enum.GetName(kind));

        // A token with two spellings has two lexemes; the first one names it.
        var lexeme = field.GetCustomAttributes<LexemeAttribute>().FirstOrDefault();
        var keyword = field.GetCustomAttribute<KeywordAttribute>();

        if (lexeme is not null)
        {
            return lexeme.Lexeme;
        }

        if (keyword is not null)
        {
            return keyword.Keyword;
        }

        return Enum.GetName(kind);
    }

    public bool ConsumeIfMatch(TokenType kind)
    {
        var result = false;
        if (IsMatch(kind))
        {
            result = true;
            NextToken();
        }

        return result;
    }

    public bool IsMatch(TokenType kind)
    {
        return Current.Type == kind;
    }

    public bool IsMatch(params TokenType[] kinds)
    {
        var result = false;
        foreach (var kind in kinds)
        {
            result |= IsMatch(kind);
        }

        return result;
    }

    public Token Match(TokenType kind)
    {
        if (Current.Type == kind)
        {
            return NextToken();
        }

        Messages.Add(
            Message.Error($"Expected '{GetTokenRepresentation(kind)}' but got '{GetTokenRepresentation(Current.Type)}'",
                ErrorPosition()));

        NextToken();

        return Token.Invalid;
    }

    // Positions past the end of the document (typically at EOF) would throw, so clamp them to the document.
    private TextFilePosition ErrorPosition() =>
        _document.SafePosition(Current.Start, Current.Text.Length, Current.Line, Current.Column);

    public Token NextToken()
    {
        var current = Current;

        // The end of the file stays the current token: a parser that keeps asking for the next token then can not
        // run past the document, which previously grew both the position and the message list without bound.
        if (Position < _tokens.Count - 1)
        {
            Position++;
        }

        return current;
    }

    // True once the current token is the last one of the document.
    public bool AtEnd => Position >= _tokens.Count - 1;

    // Every rule looks at tokens through here, so a rule that stops making progress runs out of steps.
    public Token Peek(int offset)
    {
        if (++_steps > _stepLimit || Messages.Count > MaxMessages)
        {
            throw new ParseAbortedException("The parser gave up: this file needs too many steps to read");
        }

        if ((_steps & 1023) == 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();
        }

        var index = Position + offset;
        if (index >= _tokens.Count)
        {
            return _tokens[_tokens.Count - 1];
        }

        return _tokens[index];
    }
}
