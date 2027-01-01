using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins.Templates;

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

        // Compile-time constructs (`$if`, `$let`, `$init`, `$factory`, loops) are kept as one placeholder with their
        // span, so the expander can read the construct back from the document text.
        if (PlaceholderParserHelpers.IsLogicKeyword(iterator.Current) || iterator.Current.Text == "rule")
            return PlaceholderParserHelpers.Parse(iterator, parser);

        iterator.Match(TokenType.Identifier);

        // `$fields { … }` and `$fields(", ") { … }` are repetitions the mixin expander replaces, so the statement is a
        // placeholder and the block is skipped instead of being read as statements.
        if (iterator.IsMatch(TokenType.OpenCurly) || iterator.IsMatch(TokenType.OpenParen))
        {
            var afterName = iterator.Position;

            if (iterator.Prev.Text == "splice"
                && PlaceholderParserHelpers.TryParseSplice(iterator) is { } splice)
                return splice;

            if (iterator.Prev.Text is "fields" or "properties"
                && TryParseMemberLoop(iterator, parser, iterator.Prev.Text == "properties") is { } loop)
                return loop;

            if (iterator.Prev.Text == "code"
                && parser.TryParseRuleCode(new Identifier("code")) is { } code)
                return code;

            iterator.Position = afterName;
            PlaceholderDirectives.CheckBlock(parser, iterator.Prev);
            parser.SkipPlaceholderArguments();

            return new SkippedPlaceholder();
        }

        // `$name;`, `$name.Member;` and `$name(...);` are ordinary expression statements, which know the placeholder
        // and its postfix operators.
        iterator.Position = start;

        return ExpressionStatementParser.Parse(iterator, parser);
    }

    // Reads `$fields { statements }` or `$properties { statements }` as a loop. The body is read ahead: when it does
    // not parse as statements, or no block follows, nothing is consumed and the caller skips the block as it always
    // did.
    private static AstNode? TryParseMemberLoop(TokenIterator iterator, Parser parser, bool isProperties)
    {
        var separator = string.Empty;

        if (iterator.IsMatch(TokenType.OpenParen))
        {
            iterator.NextToken();
            var parts = new List<string>();

            while (!iterator.IsMatch(TokenType.CloseParen) && !iterator.IsMatch(TokenType.EOF))
                parts.Add(iterator.NextToken().Text);

            iterator.Match(TokenType.CloseParen);
            separator = string.Concat(parts).Trim('"', '\'');
        }

        if (!iterator.IsMatch(TokenType.OpenCurly))
            return null;

        var messages = iterator.Messages.Count;
        var parserMessages = parser.Messages.Count;
        var body = new List<AstNode>();

        iterator.NextToken();

        while (!iterator.IsMatch(TokenType.CloseCurly) && !iterator.IsMatch(TokenType.EOF)
               && iterator.Messages.Count == messages && parser.Messages.Count == parserMessages)
        {
            parser.SkipDocComments();
            if (iterator.IsMatch(TokenType.CloseCurly))
            {
                break;
            }

            body.Add(parser.InvokeStatementParsePoint());
        }

        if (iterator.Messages.Count != messages || parser.Messages.Count != parserMessages
                                                || !iterator.IsMatch(TokenType.CloseCurly))
        {
            iterator.Messages.RemoveRange(messages, iterator.Messages.Count - messages);
            parser.Messages.RemoveRange(parserMessages, parser.Messages.Count - parserMessages);

            return null;
        }

        iterator.NextToken();

        return new MemberLoop(isProperties ? MixinMemberKindName.Property : MixinMemberKindName.Field, separator,
            body);
    }
}