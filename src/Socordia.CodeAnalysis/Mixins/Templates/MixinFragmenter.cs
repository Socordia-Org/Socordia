using System.Runtime.CompilerServices;
using System.Text;

namespace Socordia.CodeAnalysis.Mixins.Templates;

// Reads the code of a mixin as the fragments it is made of, so the template holds what the code means instead of a
// text a later stage would have to search again.
//
// `$rule` blocks are left out: they are the rules of the template and carry no member. `$value` is read only inside a
// rule, where it stands for the expression of the `$code` placeholder.
public static class MixinFragmenter
{
    // The markers that stand furthest into the text first, so `$fieldType` is not read as `$field` and a following
    // letter.
    private const string FieldLoopMarker = "$fields";
    private const string DocMarker = "$doc";
    private const string PropertyLoopMarker = "$properties";
    private const string RuleMarker = "$rule(";
    private const string RuleCodeMarker = "$code(";
    private const string FieldTypeMarker = "$fieldType";
    private const string PropertyTypeMarker = "$propertyType";
    private const string ElementTypeMarker = "$elementType";
    private const string FieldNameMarker = "$field";
    private const string PropertyNameMarker = "$property";
    private const string ValueMarker = "$value";
    private const string TypeConditionMarker = "$if $type";
    private const string TypeStartsWithMarker = ".StartsWith(";
    private const string SelfMarker = "SELF";

    private static readonly string[] LoopNames =
        ["fields", "properties", "members", "methods", "parameters", "constructors", "indexers", "attributes", "constants"];

    private static readonly string[] IsMutableOrStaticKeywords = ["$isMutable", "$isStatic"];

    private static readonly string[] TransformNames =
        ["upper", "lower", "pascal", "camel", "snake", "prefix", "suffix", "concat", "length", "trim", "replace",
            "gensym", "raw", "quote"];

    private static readonly System.Text.RegularExpressions.Regex OtherTypeOption = new(
        """^of:(?<type>[^,<]+(?:<.*>)?)\s*(?:,\s*(?:separator:\s*)?["'](?<separator>.*?)["']?)?$""");

    // `variadicName` is the variadic type parameter of the mixin, or null when it has none; `$types` loops over it.
    public static IReadOnlyList<TemplateFragment> Fragmentize(string code, IReadOnlyCollection<string> parameters,
        bool inRule = false, IReadOnlyCollection<string>? typeParameters = null, string? variadicName = null)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var fragments = new List<TemplateFragment>();
        var text = new StringBuilder();
        var index = 0;

        while (index < code.Length)
        {
            // A rule stands in the body but is no code of the member; it belongs to the template's rules.
            if (StartsAt(code, index, RuleMarker) && !(index > 0 && MixinSourceText.TextPart(code[index - 1]))
                                                   && RuleBlockEnd(code, index) is var ruleEnd && ruleEnd > index)
            {
                index = ruleEnd;
                continue;
            }

            // `$doc("…")` becomes a `///` doc comment whose placeholders are read like those of the member.
            if (!(index > 0 && MixinSourceText.TextPart(code[index - 1]))
                && DocAt(code, index, parameters, inRule, typeParameters) is { } doc)
            {
                if (text.Length > 0)
                {
                    fragments.Add(new TemplateLiteral(text.ToString()));
                    text.Clear();
                }

                index = doc.End;
                fragments.AddRange(doc.Fragments);
                continue;
            }

            var marker = MarkerAt(code, index, parameters, inRule, typeParameters, variadicName);

            // A marker that consumes nothing would be matched here again and again.
            if (marker is { } empty && empty.End <= index)
                throw new InvalidOperationException($"The mixin could not be read at offset {index}.");

            if (marker is null)
            {
                text.Append(code[index]);
                index++;
                continue;
            }

            if (text.Length > 0)
            {
                fragments.Add(new TemplateLiteral(text.ToString()));
                text.Clear();
            }

            index = marker.Value.End;
            fragments.Add(marker.Value.Fragment);
        }

        if (text.Length > 0)
            fragments.Add(new TemplateLiteral(text.ToString()));

        return fragments;
    }

    // The marker at the position, or null when the position holds plain code. `End` is the first character after it.
    private static (TemplateFragment Fragment, int End)? MarkerAt(string code, int index,
        IReadOnlyCollection<string> parameters, bool inRule, IReadOnlyCollection<string>? typeParameters,
        string? variadicName = null)
    {
        // `my$fields` is part of an identifier, not a marker. The other markers are read even after a letter, because
        // `__$field` names a parameter after a field.
        var partOfName = index > 0 && MixinSourceText.TextPart(code[index - 1]);

        // A `$quote` binding and a `$splice` are structured fragments, so the quoted code keeps its placeholders and
        // loops instead of becoming text a later stage would have to read again.
        if (!partOfName && QuoteBindingAt(code, index, parameters, inRule, typeParameters) is { } quote)
            return (quote.Fragment, quote.End);

        if (!partOfName && SpliceAt(code, index) is { } splice)
            return (new TemplateSplice(splice.Name), splice.End);

        // Compile-time logic is kept as one raw literal; the expander evaluates it with the target's metadata.
        if (!partOfName && RawLogicAt(code, index) is { } raw)
            return (new TemplateLiteral(raw.Text), raw.End);

        // `$types(<separator>) { ... }` repeats its body once per variadic type argument. The body is kept as text here
        // and fragmented only when the loop is rendered, so the loop itself is not read again as a loop.
        if (!partOfName && variadicName is not null && StartsAt(code, index, "$types")
            && IdentifierEnd(code, index + "$types".Length))
        {
            var after = index + "$types".Length;
            var separator = MixinSourceText.ReadSeparator(code, ref after);
            var open = code.IndexOf('{', after);

            if (open >= 0 && MixinSourceText.MatchingBrace(code, open) is var typesClose && typesClose > open)
            {
                // The body is fragmented once, here, so `$value` inside it is a TemplateValue and the loop renders it per type.
                // `inRule` is set so that `$value` inside the body is the current type, as it is in a rule.
                var body = Fragmentize(code[(open + 1)..typesClose], parameters, inRule: true, typeParameters);
                return (new TemplateTypeLoop(variadicName, separator ?? string.Empty, body), typesClose + 1);
            }
        }

        if (!partOfName && LoopMarkerAt(code, index, out var loopKind, out var loopMarker))
        {
            var after = index + loopMarker.Length;

            if (IdentifierEnd(code, after))
            {
                var option = MixinSourceText.ReadSeparator(code, ref after);
                var open = code.IndexOf('{', after);

                if (open >= 0 && MixinSourceText.MatchingBrace(code, open) is var close && close > open)
                {
                    var body = Fragmentize(code[(open + 1)..close], parameters, inRule, typeParameters);

                    // `$fields(of: Type)` names another type; any other text in the parentheses is the separator.
                    if (option is not null && OtherTypeOption.Match(option) is { Success: true } of)
                    {
                        return (new TemplateMemberLoop(loopKind, of.Groups["separator"].Value, body,
                            of.Groups["type"].Value.Trim()), close + 1);
                    }

                    return (new TemplateMemberLoop(loopKind, option ?? string.Empty, body), close + 1);
                }
            }
        }

        if (!partOfName && StartsAt(code, index, TypeConditionMarker))
        {
            var condition = TypeConditionAt(code, index, parameters, inRule, typeParameters);

            if (condition is not null)
                return condition;
        }

        if (StartsAt(code, index, RuleCodeMarker))
        {
            var close = code.IndexOf(')', index);

            if (close > index)
            {
                var arguments = code[(index + RuleCodeMarker.Length)..close]
                    .Split(',', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

                if (arguments.Length == 2)
                    return (new TemplateRuleCode(arguments[0], arguments[1]), close + 1);
            }
        }

        if (StartsAt(code, index, FieldTypeMarker) && IdentifierEnd(code, index + FieldTypeMarker.Length))
            return (new TemplateMemberType(MixinMemberKindName.Field), index + FieldTypeMarker.Length);

        if (StartsAt(code, index, PropertyTypeMarker) && IdentifierEnd(code, index + PropertyTypeMarker.Length))
            return (new TemplateMemberType(MixinMemberKindName.Property), index + PropertyTypeMarker.Length);

        if (StartsAt(code, index, ElementTypeMarker) && IdentifierEnd(code, index + ElementTypeMarker.Length))
            return (new TemplateElementType(), index + ElementTypeMarker.Length);

        if (StartsAt(code, index, FieldNameMarker) && IdentifierEnd(code, index + FieldNameMarker.Length))
            return (new TemplateMemberName(MixinMemberKindName.Field), index + FieldNameMarker.Length);

        if (StartsAt(code, index, PropertyNameMarker) && IdentifierEnd(code, index + PropertyNameMarker.Length))
            return (new TemplateMemberName(MixinMemberKindName.Property), index + PropertyNameMarker.Length);

        if (inRule && StartsAt(code, index, ValueMarker) && IdentifierEnd(code, index + ValueMarker.Length))
            return (new TemplateValue(), index + ValueMarker.Length);

        if (code[index] == '$')
        {
            foreach (var parameter in parameters)
            {
                if (StartsAt(code, index, "$" + parameter) && IdentifierEnd(code, index + parameter.Length + 1))
                {
                    var end = index + parameter.Length + 1;
                    var transformsEnd = ReadTransforms(code, end);
                    return (new TemplateArgument(parameter, code[end..transformsEnd]), transformsEnd);
                }
            }

            // `$argN`, the N-th argument of the attribute: a placeholder even though no parameter declares it, so an
            // index past the arguments is reported when the template renders.
            if (ArgumentPlaceholderAt(code, index) is { } argument)
            {
                var transformsEnd = ReadTransforms(code, argument.End);
                return (new TemplateArgument(argument.Name, code[argument.End..transformsEnd]), transformsEnd);
            }
        }

        if (typeParameters is not null)
        {
            foreach (var typeParameter in typeParameters)
            {
                if (!partOfName && typeParameter.Length > 0 && StartsAt(code, index, typeParameter)
                                && IdentifierEnd(code, index + typeParameter.Length))
                    return (new TemplateArgument(typeParameter), index + typeParameter.Length);
            }
        }

        if (!partOfName && StartsAt(code, index, SelfMarker) && IdentifierEnd(code, index + SelfMarker.Length))
            return (new TemplateSelf(), index + SelfMarker.Length);

        return null;
    }

    // Reads `$doc("…")` into doc-comment text and fragments its placeholders. Plain text is wrapped in a `summary`
    // element; text that already holds XML markup is kept as written.
    private static (IReadOnlyList<TemplateFragment> Fragments, int End)? DocAt(string code, int index,
        IReadOnlyCollection<string> parameters, bool inRule, IReadOnlyCollection<string>? typeParameters)
    {
        if (!StartsAt(code, index, DocMarker) || !IdentifierEnd(code, index + DocMarker.Length))
            return null;

        var cursor = index + DocMarker.Length;

        while (cursor < code.Length && char.IsWhiteSpace(code[cursor]))
            cursor++;

        if (cursor >= code.Length || code[cursor] != '(')
            return null;

        cursor++;

        while (cursor < code.Length && char.IsWhiteSpace(code[cursor]))
            cursor++;

        if (cursor >= code.Length || code[cursor] is not ('"' or '\''))
            return null;

        var quote = code[cursor];
        cursor++;
        var content = new StringBuilder();

        for (; cursor < code.Length; cursor++)
        {
            var current = code[cursor];

            if (current == quote)
                break;

            if (current == '\\' && cursor + 1 < code.Length)
            {
                cursor++;
                content.Append(code[cursor] switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    _ => code[cursor]
                });
                continue;
            }

            content.Append(current);
        }

        if (cursor >= code.Length || code[cursor] != quote)
            return null;

        cursor++;

        while (cursor < code.Length && char.IsWhiteSpace(code[cursor]))
            cursor++;

        if (cursor >= code.Length || code[cursor] != ')')
            return null;

        var text = DocText(content.ToString());
        return (Fragmentize(text, parameters, inRule, typeParameters), cursor + 1);
    }

    // Turns the content of a `$doc` into `///` lines. Each line after the first starts with the indentation of a
    // member, so a doc remains aligned after the expansion prepends the member's indentation.
    private static string DocText(string content)
    {
        var text = content.Replace("\r\n", "\n").Replace('\r', '\n');

        if (!text.Contains('<'))
        {
            var escaped = System.Security.SecurityElement.Escape(text) ?? text;
            text = text.Contains('\n')
                ? "<summary>\n" + escaped + "\n</summary>"
                : "<summary>" + escaped + "</summary>";
        }

        var lines = text.Split('\n')
            .Select(line => line.Length == 0 ? "///" : "/// " + line);
        return string.Join("\n    ", lines);
    }

    // `$if $type.StartsWith("prefix") { body }`, read as one block. Returns null when the text is not that form.
    private static (TemplateFragment Fragment, int End)? TypeConditionAt(string code, int index,
        IReadOnlyCollection<string> parameters, bool inRule, IReadOnlyCollection<string>? typeParameters)
    {
        var rest = index + TypeConditionMarker.Length;

        if (!StartsAt(code, rest, TypeStartsWithMarker))
            return null;

        var argumentStart = rest + TypeStartsWithMarker.Length;
        var argumentEnd = code.IndexOf('"', argumentStart + 1);
        var closeParen = argumentEnd < 0 ? -1 : code.IndexOf(')', argumentEnd);

        if (argumentEnd < 0 || closeParen < 0 || code[argumentStart] != '"')
            return null;

        var prefix = code[(argumentStart + 1)..argumentEnd];
        var open = code.IndexOf('{', closeParen);

        if (open < 0 || (MixinSourceText.MatchingBrace(code, open) is var close && close <= open))
            return null;

        var body = Fragmentize(code[(open + 1)..close], parameters, inRule, typeParameters);

        return (new TemplateTypeCondition(prefix, body), close + 1);
    }

    // `$let name = $quote { … };` or `$const name = $quote { … };`, read as one binding. Returns null when the text is
    // not that form, so the construct falls back to raw logic.
    private static (TemplateFragment Fragment, int End)? QuoteBindingAt(string code, int index,
        IReadOnlyCollection<string> parameters, bool inRule, IReadOnlyCollection<string>? typeParameters)
    {
        var isConst = StartsAt(code, index, "$const") && IdentifierEnd(code, index + "$const".Length);

        if (!isConst && !(StartsAt(code, index, "$let") && IdentifierEnd(code, index + "$let".Length)))
            return null;

        var cursor = index + (isConst ? "$const".Length : "$let".Length);
        cursor = SkipWhitespace(code, cursor);

        if (cursor < code.Length && code[cursor] == '$')
            cursor++;

        var nameStart = cursor;

        while (cursor < code.Length && MixinSourceText.TextPart(code[cursor]))
            cursor++;

        if (cursor == nameStart)
            return null;

        var name = code[nameStart..cursor];
        cursor = SkipWhitespace(code, cursor);

        if (cursor >= code.Length || code[cursor] != '=')
            return null;

        cursor = SkipWhitespace(code, cursor + 1);

        if (!StartsAt(code, cursor, "$quote") || !IdentifierEnd(code, cursor + "$quote".Length))
            return null;

        cursor = SkipWhitespace(code, cursor + "$quote".Length);

        if (cursor >= code.Length || code[cursor] != '{')
            return null;

        var close = MixinSourceText.MatchingBrace(code, cursor);
        if (close < 0)
            return null;

        var end = SkipWhitespace(code, close + 1);
        if (end >= code.Length || code[end] != ';')
            return null;

        var body = Fragmentize(code[(cursor + 1)..close], parameters, inRule, typeParameters);

        return (new TemplateQuoteBinding(name, isConst, body), end + 1);
    }

    // `$splice(name)` or `$splice($name)`: returns the name of the binding and the position after the closing
    // parenthesis.
    private static (string Name, int End)? SpliceAt(string code, int index)
    {
        if (!StartsAt(code, index, "$splice") || !IdentifierEnd(code, index + "$splice".Length))
            return null;

        var cursor = SkipWhitespace(code, index + "$splice".Length);

        if (cursor >= code.Length || code[cursor] != '(')
            return null;

        cursor = SkipWhitespace(code, cursor + 1);

        if (cursor < code.Length && code[cursor] == '$')
            cursor++;

        var nameStart = cursor;

        while (cursor < code.Length && MixinSourceText.TextPart(code[cursor]))
            cursor++;

        if (cursor == nameStart)
            return null;

        var name = code[nameStart..cursor];
        cursor = SkipWhitespace(code, cursor);

        if (cursor >= code.Length || code[cursor] != ')')
            return null;

        return (name, cursor + 1);
    }

    private static int SkipWhitespace(string code, int index)
    {
        while (index < code.Length && char.IsWhiteSpace(code[index]))
            index++;

        return index;
    }

    // The position after the semicolon that ends the statement at `start`, skipping semicolons inside strings and
    // nested blocks. Returns -1 when the statement does not end.
    private static int StatementEnd(string code, int start)
    {
        var depth = 0;

        for (var index = start; index < code.Length; index++)
        {
            if (code[index] is '"' or '\'')
            {
                var quote = code[index];

                for (index++; index < code.Length && code[index] != quote; index++)
                {
                    if (code[index] == '\\')
                        index++;
                }

                if (index >= code.Length)
                    return -1;

                continue;
            }

            if (code[index] is '(' or '[' or '{')
                depth++;
            else if (code[index] is ')' or ']' or '}')
                depth = Math.Max(0, depth - 1);
            else if (code[index] == ';' && depth == 0)
                return index + 1;
        }

        return -1;
    }

    private static (string Text, int End)? RawLogicAt(string code, int index)
    {
        if (code[index] != '$')
            return null;

        // A call stays whole, so variables in its arguments are read by the expression and not split off as code.
        foreach (var call in new[] { "error", "warning", "typeof" })
        {
            var open = index + call.Length + 1;

            if (StartsAt(code, index, "$" + call + "(") && MatchingParen(code, open) is var paren
                                                        && paren > open)
            {
                var after = paren + 1;
                if (call != "typeof" && after < code.Length && code[after] == ';')
                    after++;

                return (code[index..(paren + 1)], after);
            }
        }

        foreach (var keyword in new[] { "if", "when", "let", "const", "init", "factory", "type" })
        {
            if (!StartsAt(code, index, "$" + keyword) || !IdentifierEnd(code, index + keyword.Length + 1))
                continue;

            if (keyword is "let" or "const")
            {
                var statementEnd = StatementEnd(code, index);
                return statementEnd > index ? (code[index..statementEnd], statementEnd) : null;
            }

            var open = code.IndexOf('{', index);
            if (open < 0 || (MixinSourceText.MatchingBrace(code, open) is var close && close < open))
                return null;

            var end = close + 1;

            if (keyword is "if" or "when")
            {
                while (true)
                {
                    var rest = code[end..].TrimStart();
                    var skipped = code.Length - rest.Length;

                    if (!StartsAt(code, skipped, "$else"))
                        break;

                    var after = skipped + "$else".Length;
                    var tail = code[after..].TrimStart();
                    var next = after + (code.Length - after - tail.Length);

                    if (tail.StartsWith("if", StringComparison.Ordinal) || tail.StartsWith("when", StringComparison.Ordinal))
                    {
                        var conditionStart = tail.StartsWith("if", StringComparison.Ordinal) ? next + 2 : next + 4;
                        open = code.IndexOf('{', conditionStart);
                        if (open < 0 || (MixinSourceText.MatchingBrace(code, open) is var elseClose && elseClose < open))
                            break;

                        end = elseClose + 1;
                        continue;
                    }

                    open = code.IndexOf('{', next);
                    if (open < 0 || (MixinSourceText.MatchingBrace(code, open) is var finalClose && finalClose < open))
                        break;

                    end = finalClose + 1;
                    break;
                }
            }

            return (code[index..end], end);
        }

        foreach (var loop in LoopNames)
        {
            if (!StartsAt(code, index, "$" + loop) || !IdentifierEnd(code, index + loop.Length + 1))
                continue;

            var open = code.IndexOf('{', index);
            if (open < 0 || (MixinSourceText.MatchingBrace(code, open) is var close && close < open))
                return null;

            var header = code[(index + loop.Length + 1)..open];

            if (loop is not ("fields" or "properties")
                || header.Contains("where:", StringComparison.Ordinal)
                || header.Contains("order:", StringComparison.Ordinal)
                || header.Contains("descending:", StringComparison.Ordinal)
                || header.Contains("separator:", StringComparison.Ordinal))
                return (code[index..(close + 1)], close + 1);

            return null;
        }

        foreach (var keyword in IsMutableOrStaticKeywords)
        {
            if (!StartsAt(code, index, keyword) || !IdentifierEnd(code, index + keyword.Length))
                continue;

            var end = index + keyword.Length;

            if (end < code.Length && code[end] == '(')
            {
                var close = MatchingParen(code, end);
                if (close > end)
                    return (code[index..(close + 1)], close + 1);
            }

            return (code[index..end], end);
        }

        if (StartsAt(code, index, "$field|") || StartsAt(code, index, "$property|"))
        {
            var end = index + (code[index + 1] == 'f' ? "$field".Length : "$property".Length);
            end = ReadTransforms(code, end);
            return (code[index..end], end);
        }

        foreach (var transform in TransformNames)
        {
            if (!StartsAt(code, index, "$" + transform) || !IdentifierEnd(code, index + transform.Length + 1))
                continue;

            if (StartsAt(code, index, "$" + transform + "("))
            {
                var close = MatchingParen(code, index + transform.Length + 1);
                if (close > index)
                    return (code[index..(close + 1)], close + 1);
            }
        }

        return null;
    }

    // `$argN` at `index`: the name without the `$`, and where the name ends. `$argCount` is not an index, so it is not one.
    private static (string Name, int End)? ArgumentPlaceholderAt(string code, int index)
    {
        const string prefix = "$arg";
        if (!StartsAt(code, index, prefix))
            return null;

        var digitsStart = index + prefix.Length;
        var end = digitsStart;

        while (end < code.Length && char.IsAsciiDigit(code[end]))
            end++;

        if (end == digitsStart || !IdentifierEnd(code, end))
            return null;

        return (code[(index + 1)..end], end);
    }

    private static int ReadTransforms(string code, int index)
    {
        while (index < code.Length)
        {
            var space = index;
            while (space < code.Length && char.IsWhiteSpace(code[space]))
                space++;

            if (space >= code.Length || code[space] != '|')
                return index;

            var nameStart = space + 1;
            var nameEnd = nameStart;
            while (nameEnd < code.Length && MixinSourceText.TextPart(code[nameEnd]))
                nameEnd++;

            if (nameEnd == nameStart)
                return index;

            index = nameEnd;

            if (index < code.Length && code[index] == '(')
            {
                var close = MatchingParen(code, index);
                if (close < 0)
                    return index;

                index = close + 1;
            }
        }

        return index;
    }

    private static int MatchingParen(string code, int open)
    {
        var depth = 0;
        var quote = '\0';

        for (var index = open; index < code.Length; index++)
        {
            var current = code[index];

            if (quote != '\0')
            {
                if (current == quote && (index == 0 || code[index - 1] != '\\'))
                    quote = '\0';
                continue;
            }

            if (current is '"' or '\'')
            {
                quote = current;
                continue;
            }

            if (current == '(')
                depth++;
            else if (current == ')' && --depth == 0)
                return index;
        }

        return -1;
    }

    private static bool StartsAt(string code, int index, string marker) =>
        index + marker.Length <= code.Length && string.CompareOrdinal(code, index, marker, 0, marker.Length) == 0;

    // The loop marker at the position, and the member kind it repeats for.
    private static bool LoopMarkerAt(string code, int index, out MixinMemberKindName kind, out string marker)
    {
        if (StartsAt(code, index, PropertyLoopMarker))
        {
            kind = MixinMemberKindName.Property;
            marker = PropertyLoopMarker;
            return true;
        }

        kind = MixinMemberKindName.Field;
        marker = FieldLoopMarker;
        return StartsAt(code, index, FieldLoopMarker);
    }

    // The position after the `$rule(side, Type, …) { … }` block at the index, or -1 when it is not one.
    private static int RuleBlockEnd(string code, int index)
    {
        var close = code.IndexOf(')', index);
        var open = code.IndexOf('{', close < 0 ? index : close);

        if (close < 0 || open < 0)
            return -1;

        var end = MixinSourceText.MatchingBrace(code, open);

        return end < 0 ? -1 : end + 1;
    }

    // True when the marker ends before a letter, a digit or an underscore, so `SELFish` is a name and not `SELF`.
    private static bool IdentifierEnd(string code, int index) =>
        index >= code.Length || !MixinSourceText.TextPart(code[index]);
}