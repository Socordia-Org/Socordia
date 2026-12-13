using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

// A placeholder of a mixin body: `$name`, optionally followed by a block (`$fields { … }`). The expander replaces
// the placeholder with generated code before anything is compiled, so the parser only has to keep the surrounding
// declaration parseable.
public sealed class PlaceholderStatementParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        // The dispatcher consumes the `$` before the statement is parsed, so the placeholder starts one token back.
        var start = iterator.Position - 1;

        iterator.Match(TokenType.Identifier);

        // `$fields { … }` and `$fields(", ") { … }` are repetitions the mixin expander replaces, so the statement is a
        // placeholder and the block is skipped instead of being read as statements.
        if (iterator.IsMatch(TokenType.OpenCurly) || iterator.IsMatch(TokenType.OpenParen))
        {
            parser.SkipPlaceholderArguments();

            return new EmptyNode();
        }

        // `$name;`, `$name.Member;` and `$name(...);` are ordinary expression statements, which know the placeholder
        // and its postfix operators.
        iterator.Position = start;

        return ExpressionStatementParser.Parse(iterator, parser);
    }
}