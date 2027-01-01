using Socordia.CodeAnalysis.Core;
using Socordia.CodeAnalysis.Core.Attributes;
using System.Reflection;
using System.Text;

namespace Socordia.CodeAnalysis.Parsing;

public sealed class Lexer : BaseLexer
{
    private static readonly Dictionary<string, TokenType> SymbolTokens = new(StringComparer.Ordinal);

    static Lexer()
    {
        var typeValues = (TokenType[])Enum.GetValues(typeof(TokenType));

        foreach (var op in typeValues)
        {
            var attributes = op.GetType()
                .GetField(Enum.GetName(op)).GetCustomAttributes<LexemeAttribute>(true);

            if (attributes != null && attributes.Any())
            {
                foreach (var attribute in attributes)
                {
                    SymbolTokens.Add(attribute.Lexeme, op);
                }
            }
        }

        SymbolTokens = new Dictionary<string, TokenType>(SymbolTokens.OrderByDescending(_ => _.Key.Length));
    }

    protected override Token NextToken()
    {
        SkipWhitespaces();

        // Check for doc comments before SkipComments: "///" also matches "//" and would be
        // swallowed as a line comment otherwise.
        if (IsMatch("///"))
        {
            return LexDocComment();
        }

        SkipComments();

        // A doc comment may follow a line or block comment.
        if (IsMatch("///"))
        {
            return LexDocComment();
        }

        if (_position >= _document.Text.Length)
        {
            return new Token(TokenType.EOF, "\0", _position, _position, _line, _column);
        }

        if (Current() == '\'')
        {
            return LexCharLiteral();
        }

        if (Current() == '"')
        {
            return LexDoubleQuoteString();
        }

        if (IsMatch("0x"))
        {
            return LexHexNumber();
        }

        if (IsMatch("0b"))
        {
            return LexBinaryNumber();
        }

        if (char.IsDigit(Current()))
        {
            return LexDecimalNumber();
        }

        if (IsIdentifierStartDigit())
        {
            var identifier = LexIdentifier();

            if (IsOperatorIdentifier(identifier))
            {
                identifier.Type = GetOperatorKind(identifier);
            }

            return identifier;
        }

        foreach (var symbol in SymbolTokens)
        {
            if (IsMatch(symbol.Key))
            {
                return LexSymbol(symbol);
            }
        }

        ReportError();

        return Token.Invalid;
    }

    private Token LexDocComment()
    {
        var oldPos = _position;
        var contentBuilder = new StringBuilder();

        while (true)
        {
            var line = ReadLine().TrimStart('/').Trim();
            if (line.Length > 0)
            {
                contentBuilder.AppendLine(line);
            }

            SkipWhitespaces();
            if (!IsMatch("///"))
            {
                break;
            }
        }

        return new Token(TokenType.DocComment, contentBuilder.ToString(), oldPos, _position, _line, _column);
    }

    private string ReadLine()
    {
        var sb = new StringBuilder();

        while (Current() != '\n' && Current() != '\0')
        {
            sb.Append(Current());
            Advance();
            _column++;
        }

        Advance();
        _column = 0;
        _line++;

        return sb.ToString();
    }

    private static bool IsBinaryDigit(char c)
    {
        return c == '0' || c == '1';
    }

    private static bool IsHex(char c)
    {
        return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
    }

    private TokenType GetOperatorKind(Token identifier)
    {
        foreach (var s in SymbolTokens)
        {
            if (identifier.Text == s.Key)
            {
                return s.Value;
            }
        }

        return TokenType.Identifier;
    }

    private bool IsIdentifierDigit()
    {
        // A unit name may carry a superscript, so `m²` and `m³` stay one identifier. They are no identifier start:
        // the character before them has to be a letter.
        return char.IsLetterOrDigit(Current()) || Current() == '_' || Current() is '\u00B2' or '\u00B3';
    }

    private bool IsIdentifierStartDigit()
    {
        return char.IsLetter(Current()) || Current() == '_';
    }

    private bool IsMatch(string token)
    {
        var result = Current() == token[0];

        for (var i = 1; i < token.Length; i++)
        {
            if (result)
            {
                result = result && Peek(i) == token[i];
            }
        }

        return result;
    }

    private bool IsOperatorIdentifier(Token identifier)
    {
        return SymbolTokens.ContainsKey(identifier.Text);
    }

    private Token LexBinaryNumber()
    {
        _position += 2;
        _column += 2;

        var oldpos = _position;
        var oldcolumn = _column;

        while (IsBinaryDigit(Current()) || Current() == '_')
        {
            Advance();
            _column++;
        }

        return new Token(TokenType.BinNumber,
            _document.Text.Substring(oldpos, _position - oldpos).Replace("_", string.Empty), oldpos, _position,
            _line, oldcolumn);
    }

    private Token LexCharLiteral()
    {
        var oldpos = ++_position;
        var oldColumn = _column;

        if (Current() == '\n' || Current() == '\r')
        {
            var range = _document.SafePosition(_position, 1, _line, _column);
            Messages.Add(Message.Error("Unterminated Char-Literal", range));

            return Token.Invalid;
        }

        while (Peek() != '\'' && Peek() != '\0')
        {
            Advance();
            _column++;
        }

        _column += 2;

        return new Token(TokenType.CharLiteral, _document.Text.Substring(oldpos, _position - oldpos), oldpos - 1,
            ++_position, _line, oldColumn);
    }

    private Token LexDecimalNumber()
    {
        var oldpos = _position;
        var oldcolumn = _column;

        while (IsDigitOrSeparator())
        {
            _position++;
            _column++;
        }

        if (char.IsDigit(Peek(1)) && Current() == '.')
        {
            Advance();
            _column++;

            while (IsDigitOrSeparator())
            {
                Advance();
                _column++;
            }
        }

        return new Token(TokenType.Number, _document.Text.Substring(oldpos, _position - oldpos), oldpos,
            _position, _line, oldcolumn);
    }

    // An underscore is a digit separator only between two digits, so `1_000` is one number and `1_` is not.
    private bool IsDigitOrSeparator()
    {
        return char.IsDigit(Current()) || (Current() == '_' && char.IsDigit(Peek(1)));
    }

    private Token LexDoubleQuoteString()
    {
        var oldpos = ++_position;
        var oldColumn = _column;

        while (Peek() != '"' && Peek() != '\0')
        {
            if (Current() == '\n' || Current() == '\r')
            {
                var range = _document.SafePosition(_position, 1, _line, _column);
                Messages.Add(Message.Error("Unterminated String-Literal", range));

                return new Token(TokenType.StringLiteral,
                    _document.Text.Substring(oldpos, Math.Max(0, _position - oldpos - 1)), oldpos - 1, _position, _line,
                    oldColumn);
            }

            // A `${...}` hole can hold strings and braces of its own, so its closing quote is not the end of the literal.
            if (Current() == '$' && Peek(1) == '{')
            {
                SkipHole();
                continue;
            }

            // A backslash escapes the next character, so `\"` does not end the literal.
            if (Current() == '\\' && Peek(1) != '\0' && Peek(1) != '\n' && Peek(1) != '\r')
            {
                Advance();
                _column++;
            }

            Advance();
            _column++;
        }

        _column += 2;

        return new Token(TokenType.StringLiteral, _document.Text.Substring(oldpos, _position - oldpos),
            oldpos - 1, ++_position, _line, oldColumn);
    }

    // Moves past a `${...}` hole inside a string. Braces nest, and a double-quoted string inside the hole is skipped as a
    // whole. A hole that is not closed on its line leaves the rest of the line to the string lexer.
    private void SkipHole()
    {
        var depth = 0;
        while (Peek() != '\0' && Current() != '\n' && Current() != '\r')
        {
            if (Current() == '{')
            {
                depth++;
            }
            else if (Current() == '}')
            {
                depth--;
                Advance();
                _column++;
                if (depth == 0)
                {
                    return;
                }

                continue;
            }
            else if (Current() == '"')
            {
                Advance();
                _column++;
                while (Peek() != '\0' && Current() != '"' && Current() != '\n' && Current() != '\r')
                {
                    if (Current() == '\\')
                    {
                        Advance();
                        _column++;
                    }

                    Advance();
                    _column++;
                }

                if (Current() != '"')
                {
                    return;
                }
            }

            Advance();
            _column++;
        }
    }

    private Token LexHexNumber()
    {
        _position += 2;
        _column += 2;

        var oldpos = _position;
        var oldcolumn = _column;

        while (IsHex(Current()) || Current() == '_')
        {
            Advance();
            _column++;
        }

        return new Token(TokenType.HexNumber,
            _document.Text.Substring(oldpos, _position - oldpos).Replace("_", string.Empty), oldpos, _position,
            _line, oldcolumn);
    }

    private Token LexIdentifier()
    {
        var oldpos = _position;

        var oldcolumn = _column;
        while (IsIdentifierDigit())
        {
            Advance();
            _column++;
        }

        var tokenText = _document.Text.Substring(oldpos, _position - oldpos);

        return new Token(TokenUtils.GetTokenType(tokenText), tokenText, oldpos, _position, _line, oldcolumn);
    }

    private Token LexSymbol(KeyValuePair<string, TokenType> symbol)
    {
        var oldpos = _position;
        var oldColumn = _column;

        _position += symbol.Key.Length;
        _column += symbol.Key.Length;

        var text = _document.Text.Substring(oldpos, symbol.Key.Length);

        return new Token(SymbolTokens[text], text, oldpos, _position, _line, oldColumn);
    }

    private void SkipComments()
    {
        // `///` ends the skipping, because it is a doc comment; `////` is a plain separator line.
        while (IsMatch("/*") || (IsMatch("//") && (!IsMatch("///") || IsMatch("////"))))
        {
            if (IsMatch("//"))
            {
                Advance();
                Advance();
                _column++;
                _column++;

                while (Current() != '\n' && Current() != '\r' && Current() != '\0')
                {
                    Advance();
                    _column++;
                }

                if (Current() == '\n' || Current() == '\r')
                {
                    Advance();
                    _column++;
                }

                SkipWhitespaces();
            }
            else if (IsMatch("/*"))
            {
                var oldpos = _position;
                var oldLine = _line;
                var oldColumn = _column;

                Advance();
                Advance();
                _column++;
                _column++;

                while (!IsMatch("*/"))
                {
                    if (Current() == '\0')
                    {
                        break;
                    }

                    Advance();
                    _column++;
                }

                if (IsMatch("*/"))
                {
                    Advance();
                    _column++;

                    Advance();
                    _column++;
                }
                else
                {
                    var pos = _document.SafePosition(oldpos, _position, oldLine, oldColumn);
                    Messages.Add(Message.Error("Multiline comment is not closed", pos));

                    return;
                }

                SkipWhitespaces();
            }
        }
    }

    private void SkipWhitespaces()
    {
        while (char.IsWhiteSpace(Current()) && _position <= _document.Text.Length)
        {
            if (Current() == '\r' || Current() == '\n')
            {
                // \r\n is one line break, and a lone \n is one too.
                var crlf = Current() == '\r' && Peek() == '\n';
                _line++;
                _column = 1;
                Advance();

                if (crlf)
                {
                    Advance();
                }
            }
            else
            {
                Advance();
                _column++;
            }
        }
    }
}