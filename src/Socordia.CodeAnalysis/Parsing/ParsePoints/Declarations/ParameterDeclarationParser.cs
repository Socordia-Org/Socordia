using Attribute = Socordia.CodeAnalysis.AST.Attribute;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;
using Socordia.CodeAnalysis.Macros;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class ParameterDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        _ = AttributeParser.TryParse(parser, out var attributes);

        if (iterator.ConsumeIfMatch(TokenType.Ellipsis))
        {
            return ParseParams(iterator, parser, attributes);
        }

        var isOut = iterator.ConsumeIfMatch(TokenType.Out);
        var isMutable = iterator.ConsumeIfMatch(TokenType.Mutable);

        // `(x, y): Point` takes the parts of the argument: the argument has a name of its own, and the pattern names are
        // bound from it in the body.
        if (iterator.IsMatch(TokenType.OpenParen))
        {
            var pattern = ParsePattern(iterator, parser, attributes, isMutable);

            // A pattern binds the parts of an argument for the body to read. An out parameter is written by the body and
            // hands its value back, so it cannot take its parts from the caller.
            if (isOut && pattern is ParameterDeclaration patternParameter)
            {
                patternParameter.AddError("A pattern can only be used on a plain parameter, not on an out parameter");
            }

            return pattern;
        }

        var name = ParsingHelpers.Name(iterator);

        var assertNotNull = iterator.ConsumeIfMatch(TokenType.Exclamation);

        iterator.Match(TokenType.Colon);

        var type = TypeNameParser.ParseUnion(parser);

        AstNode? defaultValue = null;

        if (iterator.Current.Type == TokenType.EqualsToken)
        {
            iterator.NextToken();

            // Only a mixin parameter of a modifier type takes a keyword as its default.
            defaultValue = type.ToString() is "modifier" or "accessModifier"
                ? ModifierParser.ParseValue(parser)
                : Expression.Parse(parser);
        }

        return new ParameterDeclaration(type, name.Text, defaultValue, assertNotNull, attributes, isOut, isMutable);
    }

    // `(x, y): Point`: the names are read in order, and the argument is named after them so it cannot clash with a
    // name of the body. A part may itself be a pattern, as in `((x, y), z)`, which nests the names.
    private static AstNode ParsePattern(TokenIterator iterator, Parser parser, List<Attribute> attributes, bool isMutable)
    {
        var names = ParsePatternNames(iterator);

        iterator.Match(TokenType.Colon);

        var type = TypeNameParser.ParseUnion(parser);

        var argumentName = "__pattern_" + string.Join("_", names.Flatten());
        var parameter = new ParameterDeclaration(type, argumentName, null, false, attributes, false, isMutable);
        parameter.PatternNames = names.Flatten().ToList();
        parameter.PatternTree = names;

        return parameter;
    }

    // Reads `(a, (b, c), d)` as a tree: a name is a leaf, a parenthesised group is a node with its parts in order.
    private static PatternNode ParsePatternNames(TokenIterator iterator)
    {
        iterator.Match(TokenType.OpenParen);

        var parts = new List<PatternNode>();
        do
        {
            parts.Add(iterator.IsMatch(TokenType.OpenParen)
                ? ParsePatternNames(iterator)
                : new PatternNode(ParsingHelpers.Name(iterator).Text, []));
        } while (iterator.ConsumeIfMatch(TokenType.Comma));

        iterator.Match(TokenType.CloseParen);

        return new PatternNode(null, parts);
    }

    // `...values: f32` names the array the extra arguments are collected in; `...f32` leaves it without a name, for a
    // function that only carries the element type. The parameter is declared as `f32[]`, which is what the call packs.
    private static AstNode ParseParams(TokenIterator iterator, Parser parser, List<Attribute> attributes)
    {
        var name = string.Empty;

        if (iterator.IsMatch(TokenType.Identifier) && iterator.Peek(1).Type == TokenType.Colon)
        {
            name = ParsingHelpers.Name(iterator).Text;

            iterator.Match(TokenType.Colon);
        }

        var elementType = TypeNameParser.ParseUnion(parser);

        return new ParameterDeclaration(new ArrayTypeName(elementType, 1, isMutable: true), name, null, false, attributes,
            false, isMutable: false, isParams: true);
    }

    public static List<ParameterDeclaration> ParseList(Parser parser, bool allowFieldLoop = false)
    {
        // A mixin may put a `$fields(…)` or `$properties(…)` marker where the parameters go: the marker is expanded
        // before a consumer reads the mixin, so the declaration only has to stay parseable - the same way a `$rule`
        // placeholder at member position is skipped.
        if (parser.Iterator.IsMatch(TokenType.Dollar))
        {
            if (allowFieldLoop && TryParseMemberLoop(parser) is { } loop)
            {
                parser.Iterator.Match(TokenType.CloseParen);

                return [loop];
            }

            SkipPlaceholder(parser.Iterator);

            parser.Iterator.Match(TokenType.CloseParen);

            return [];
        }

        var parameters = ParsingHelpers
            .ParseSeperated<ParameterDeclarationParser, ParameterDeclaration>(parser, TokenType.CloseParen);

        parameters.RemoveAll(parameter => !parameter.IsParams && string.IsNullOrEmpty(parameter.Name));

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

    // Reads `$fields(", ") { out __$field: $fieldType }` or `$properties(", ") { out __$property: $propertyType }` up
    // to the closing parenthesis of the list. Anything else leaves the position and the messages as they were, so the
    // caller skips the marker as it always did.
    private static ParameterDeclaration? TryParseMemberLoop(Parser parser)
    {
        var iterator = parser.Iterator;
        var start = iterator.Position;
        var messages = parser.Messages.Count;
        var iteratorMessages = iterator.Messages.Count;

        ParameterDeclaration? loop = null;

        if (iterator.ConsumeIfMatch(TokenType.Dollar) && iterator.IsMatch(TokenType.Identifier)
                                                       && iterator.Current.Text is "fields" or "properties")
        {
            var isProperties = iterator.Current.Text == "properties";
            iterator.NextToken();

            var separator = string.Empty;

            if (iterator.ConsumeIfMatch(TokenType.OpenParen))
            {
                var parts = new List<string>();

                while (!iterator.IsMatch(TokenType.CloseParen) && !iterator.IsMatch(TokenType.EOF))
                    parts.Add(iterator.NextToken().Text);

                iterator.Match(TokenType.CloseParen);
                separator = string.Concat(parts).Trim('"', '\'');
            }

            if (iterator.ConsumeIfMatch(TokenType.OpenCurly) && Parse(iterator, parser) is ParameterDeclaration parameter
                && !parameter.IsParams && iterator.ConsumeIfMatch(TokenType.CloseCurly)
                && iterator.IsMatch(TokenType.CloseParen) && parser.Messages.Count == messages
                && iterator.Messages.Count == iteratorMessages)
            {
                loop = new MemberLoopParameter(
                    isProperties ? MixinMemberKindName.Property : MixinMemberKindName.Field,
                    AstCloner.Clone(parameter.Type), parameter.Name, parameter.IsOut, separator);
            }
        }

        if (loop is null)
        {
            iterator.Position = start;
            parser.Messages.RemoveRange(messages, parser.Messages.Count - messages);
            iterator.Messages.RemoveRange(iteratorMessages, iterator.Messages.Count - iteratorMessages);
        }

        return loop;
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