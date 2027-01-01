namespace Socordia.CodeAnalysis.Parsing;

// The names that may follow a `$` in front of a block.
internal static class PlaceholderDirectives
{
    private static readonly HashSet<string> Names =
    [
        "fields", "properties", "members", "methods", "parameters", "constructors", "indexers", "attributes",
        "constants", "types", "if", "when", "else", "let", "const", "set", "for", "init", "factory", "type", "splice",
        "rule", "code", "quote", "error", "warning", "doc"
    ];

    // Reports `$name { … }` or `$name(…) { … }` with a name that means nothing. The iterator stands behind the name.
    public static void CheckBlock(Parser parser, Token name)
    {
        if (Names.Contains(name.Text))
            return;

        var iterator = parser.Iterator;
        var offset = 0;

        if (iterator.IsMatch(TokenType.OpenParen))
        {
            var depth = 0;

            do
            {
                var type = iterator.Peek(offset++).Type;

                if (type == TokenType.OpenParen)
                    depth++;
                else if (type == TokenType.CloseParen)
                    depth--;
                else if (type == TokenType.EOF)
                    return;
            } while (depth > 0);
        }

        if (iterator.Peek(offset).Type == TokenType.OpenCurly)
        {
            parser.AddError($"Unknown directive '${name.Text}'",
                parser.Document.SafePosition(name.Start, name.Text.Length, name.Line, name.Column));
        }
    }
}
