using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class ParameterDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        _ = AnnotationParser.TryParse(parser, out var annotations);

        if (iterator.ConsumeIfMatch(TokenType.Ellipsis))
        {
            return ParseParams(iterator, parser, annotations);
        }

        var isOut = iterator.ConsumeIfMatch(TokenType.Out);
        var isMutable = iterator.ConsumeIfMatch(TokenType.Mutable);

        var name = ParsingHelpers.Name(iterator);

        var assertNotNull = iterator.ConsumeIfMatch(TokenType.Exclamation);

        iterator.Match(TokenType.Colon);

        var type = TypeNameParser.Parse(parser);

        AstNode? defaultValue = null;

        if (iterator.Current.Type == TokenType.EqualsToken)
        {
            iterator.NextToken();

            defaultValue = Expression.Parse(parser);
        }

        return new ParameterDeclaration(type, name.Text, defaultValue, assertNotNull, annotations, isOut, isMutable);
    }

    // `...values: f32` names the array the extra arguments are collected in; `...f32` leaves it without a name, for a
    // function that only carries the element type. The parameter is declared as `f32[]`, which is what the call packs.
    private static AstNode ParseParams(TokenIterator iterator, Parser parser, List<Annotation> annotations)
    {
        var name = string.Empty;

        if (iterator.IsMatch(TokenType.Identifier) && iterator.Peek(1).Type == TokenType.Colon)
        {
            name = ParsingHelpers.Name(iterator).Text;

            iterator.Match(TokenType.Colon);
        }

        var elementType = TypeNameParser.Parse(parser);

        return new ParameterDeclaration(new ArrayTypeName(elementType, 1), name, null, false, annotations, false,
            isMutable: false, isParams: true);
    }

    public static List<ParameterDeclaration> ParseList(Parser parser)
    {
        // A mixin may put a `$fields(…)` marker where the parameters go: the marker is expanded before a consumer
        // reads the mixin, so the declaration only has to stay parseable - the same way a `$rule` placeholder at
        // member position is skipped.
        if (parser.Iterator.IsMatch(TokenType.Dollar))
        {
            SkipPlaceholder(parser.Iterator);

            parser.Iterator.Match(TokenType.CloseParen);

            return [];
        }

        var parameters = ParsingHelpers
            .ParseSeperated<ParameterDeclarationParser, ParameterDeclaration>(parser, TokenType.CloseParen);

        // A params parameter takes the trailing arguments of the call, so nothing may follow it.
        foreach (var parameter in parameters)
        {
            if (parameter.IsParams && !ReferenceEquals(parameter, parameters[^1]))
            {
                parser.AddError("A params parameter has to be the last one");
            }
        }

        return parameters;
    }

    // Skips a `$` placeholder with its optional `( … )` and its optional `{ … }` block.
    private static void SkipPlaceholder(TokenIterator iterator)
    {
        iterator.Match(TokenType.Dollar);
        iterator.Match(TokenType.Identifier);

        SkipGroup(iterator, TokenType.OpenParen, TokenType.CloseParen);
        SkipGroup(iterator, TokenType.OpenCurly, TokenType.CloseCurly);
    }

    private static void SkipGroup(TokenIterator iterator, TokenType open, TokenType close)
    {
        if (!iterator.IsMatch(open))
        {
            return;
        }

        var depth = 0;
        do
        {
            if (iterator.IsMatch(open))
            {
                depth++;
            }
            else if (iterator.IsMatch(close))
            {
                depth--;
            }

            iterator.NextToken();
        } while (depth > 0 && !iterator.IsMatch(TokenType.EOF));
    }
}