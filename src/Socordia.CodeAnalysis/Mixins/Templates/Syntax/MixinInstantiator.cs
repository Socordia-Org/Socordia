using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// What a mixin member is instantiated for: the type that includes the mixin, and the syntax of the arguments the
// reference passes. An argument is a node of the document that writes the `includes` clause, so no argument text is
// rendered or parsed again.
public sealed record MixinInstantiationContext(
    string Target,
    IReadOnlyCollection<string> TypeParameters,
    IReadOnlyDictionary<string, TemplateSyntax> Arguments,
    IReadOnlyDictionary<string, TemplateSyntax> TypeArguments,
    IReadOnlyList<TemplateField>? Fields = null,
    IReadOnlyList<MixinRuleTemplate>? Rules = null,
    IReadOnlyList<TemplateField>? Properties = null,
    string? TargetKind = null,
    IReadOnlyCollection<string>? TargetInterfaces = null,
    IReadOnlyDictionary<string, TemplateSyntax>? Quotes = null);

// Builds the syntax tree of a mixin member from its graph: `SELF` becomes the target type, a `$name` placeholder
// becomes the argument's syntax, and a type parameter becomes the type argument. When the graph names a placeholder
// the context has no node for (a default that was not written in the reference, an argument that is no simple name in
// a name position, ...), the instantiation reports failure, so the expander renders that member as text as before.
public sealed class MixinInstantiator(MixinInstantiationContext context)
{
    private static readonly string IndexKind = typeof(IndexExpression).FullName!;
    private static readonly string CallKind = typeof(CallExpression).FullName!;

    // The subject of the `$code` placeholder being applied: what `$value` stands for inside the rule.
    private TemplateSyntax? _value;

    // How many quotes are being resolved on top of each other, to stop a quote that splices itself.
    private int _spliceDepth;

    public bool TryInstantiate(TemplateSyntax graph, out AstNode node)
    {
        var resolved = Resolve(graph, null, false);

        // A quote of statements has no member to stand for in a declaration, so the text path reports it.
        node = resolved is null || resolved.Kind == TemplateGraph.BlockKind ? null! : SyntaxDecoder.Decode(resolved);

        return node is not null;
    }

    // `field` is the field or property of the loop the node stands in, or null outside a loop; `inProperty` says which
    // kind of loop it is.
    private TemplateSyntax? Resolve(TemplateSyntax node, TemplateField? field, bool inProperty)
    {
        // A loop and a loop parameter stand in a list, where the list expands them. Anywhere else they cannot be built.
        if (node.Kind == TemplateGraph.MemberLoopKind || node.Kind == TemplateGraph.MemberLoopParameterKind
            || node.Kind == TemplateGraph.MemberLoopExpressionKind)
            return null;

        // An empty node inside a member body stands for code the parser skipped, such as raw logic. The graph cannot
        // build it, so the member takes the text path where the expander evaluates it.
        if (node.Kind == TemplateGraph.EmptyNodeKind)
            return null;

        if (node.Kind == TemplateGraph.SpliceKind)
            return ResolveQuote(node, field, inProperty);

        if (node.Kind == TemplateGraph.RuleCodeKind)
            return ResolveRuleExpression(node, field, inProperty);

        if (node.Kind == TemplateGraph.StringKind)
            return ResolveString(node, field, inProperty);

        if (node.Kind == TemplateGraph.BinaryKind && TemplateGraph.IsLoopOperand(node))
            return field is null ? ResolveJoin(node) : null;

        if (node.Kind == TemplateGraph.PlaceholderKind)
            return ResolvePlaceholder(node, field, inProperty);

        if (node.Kind == TemplateGraph.IdentifierKind)
            return ResolveIdentifier(node, field, inProperty);

        if (node.Kind == TemplateGraph.SimpleTypeNameKind)
            return ResolveTypeName(node, field, inProperty);

        var properties = new List<KeyValuePair<string, SyntaxValue>>(node.Properties.Count);

        foreach (var pair in node.Properties)
        {
            if (ResolveValue(pair.Value, field, inProperty) is not { } value)
                return null;

            properties.Add(new KeyValuePair<string, SyntaxValue>(pair.Key, value));
        }

        var children = new List<TemplateSyntax>(node.Children.Count);
        var isList = node.Kind == TemplateGraph.BlockKind || node.Kind == TemplateGraph.ImplementationKind;
        var isMemberList = node.Kind == TemplateGraph.ImplementationKind;

        foreach (var child in node.Children)
        {
            // The rules of a mixin stand in its implementation block as empty nodes. The text path never sees them.
            if (node.Kind == TemplateGraph.ImplementationKind && child.Kind == TemplateGraph.EmptyNodeKind)
                continue;

            // A declaration keeps an empty node for its terminator (the `;` of a field). It holds no code, so it is no
            // skipped placeholder and the declaration builds from its other children.
            if (child.Kind == TemplateGraph.EmptyNodeKind && child.Properties.Count == 0 && child.Children.Count == 0)
                continue;

            if (!AppendChild(child, field, inProperty, isList, isMemberList, children))
                return null;
        }

        return new TemplateSyntax(node.Kind, properties, children);
    }

    // Adds what a child of a list becomes. A loop stands once per field or property, in the place of the loop node, so
    // its statements become children of the loop's parent; a loop parameter becomes one parameter per member; a quote
    // splice becomes the nodes of the quoted fragment; and a `$code` placeholder in a list of statements becomes the
    // statements of its rule. `isList` is true for a list of statements or members, `isMemberList` for the members of
    // an implementation block.
    private bool AppendChild(TemplateSyntax child, TemplateField? field, bool inProperty, bool isList,
        bool isMemberList, List<TemplateSyntax> result)
    {
        if (child.Kind == TemplateGraph.MemberLoopKind)
        {
            var loopKind = TemplateGraph.MemberKindOf(child);

            if (field is not null || inProperty
                                  || loopKind is not (MixinMemberKindName.Field or MixinMemberKindName.Property))
                return false;

            var isProperty = loopKind == MixinMemberKindName.Property;
            var members = isProperty ? context.Properties : context.Fields;

            if (members is not { } loopMembers)
                return false;

            foreach (var current in loopMembers)
            {
                foreach (var statement in child.Children)
                {
                    if (!AppendChild(statement, current, isProperty, true, isMemberList, result))
                        return false;
                }
            }

            return true;
        }

        if (child.Kind == TemplateGraph.MemberLoopParameterKind)
        {
            var loopKind = TemplateGraph.MemberKindOf(child);

            if (field is not null || inProperty
                                  || loopKind is not (MixinMemberKindName.Field or MixinMemberKindName.Property))
                return false;

            var isProperty = loopKind == MixinMemberKindName.Property;
            var members = isProperty ? context.Properties : context.Fields;

            if (members is not { } loopMembers)
                return false;

            foreach (var current in loopMembers)
            {
                if (ResolveParameter(child, current, isProperty) is not { } parameter)
                    return false;

                result.Add(parameter);
            }

            return true;
        }

        if (isList && child.Kind == TemplateGraph.RuleCodeKind)
        {
            // A rule written as an expression has no statement to stand for, so the text path decides.
            if (ApplyRule(child, field, inProperty) is not { Kind: var kind } applied || kind != TemplateGraph.BlockKind)
                return false;

            result.AddRange(applied.Children);

            return true;
        }

        if (child.Kind == TemplateGraph.ConditionKind)
        {
            // A condition on an argument is decided here, as the text path decides it; the chosen branch takes the place
            // of the condition. A condition that is not an argument of the mixin cannot be decided, so the member
            // falls back to text.
            if (ChooseBranch(child) is not { } chosen || !isList || isMemberList)
                return false;

            // The branch is written in the statement list like any other statements: its nodes are resolved here.
            foreach (var statement in chosen.Children)
            {
                if (Resolve(statement, field, inProperty) is not { } branchNode)
                    return false;

                result.Add(branchNode);
            }

            return true;
        }

        if (child.Kind == TemplateGraph.SpliceKind)
        {
            if (ResolveQuote(child, field, inProperty) is not { } spliced || !isList)
                return false;

            // A quote of statements brings its statements into a list of statements; a quote of members stands for one
            // member in a list of members. A block never stands for a single member.
            if (spliced.Kind == TemplateGraph.BlockKind)
            {
                if (isMemberList)
                    return false;

                result.AddRange(spliced.Children);

                return true;
            }

            result.Add(spliced);

            return true;
        }

        if (Resolve(child, field, inProperty) is not { } resolved)
            return false;

        result.Add(resolved);

        return true;
    }

    // The quoted fragment of the mixin the splice names, resolved in the context of the splice: the fragment stands
    // where the splice stands, so a splice inside a loop sees the member of the loop. Null when the mixin has no quote
    // of that name, the quote has no graph, or quotes splice each other.
    // The branch a condition chooses, read from an argument that is a boolean literal: `$if flag { … }` takes the then
    // branch when the flag is true. Null when the condition is no argument or the argument is no literal, so the member
    // is written as text.
    private TemplateSyntax? ChooseBranch(TemplateSyntax condition)
    {
        var name = TemplateGraph.StringProperty(condition, "Condition");

        if (name is null || !context.Arguments.TryGetValue(name, out var argument)
            || argument.Kind != TemplateGraph.LiteralNodeKind
            || TemplateGraph.StringProperty(argument, "Value") is not { } value
            || value is not ("true" or "false"))
            return null;

        var chosen = value == "true"
            ? condition.Children.FirstOrDefault()
            : condition.Children.Count > 1 ? condition.Children[1] : null;

        return chosen ?? new TemplateSyntax(TemplateGraph.BlockKind, [], []);
    }

    private TemplateSyntax? ResolveQuote(TemplateSyntax node, TemplateField? field, bool inProperty)
    {
        if (TemplateGraph.StringProperty(node, "Name") is not { } name || context.Quotes is not { } quotes
            || !quotes.TryGetValue(name, out var quote) || _spliceDepth >= 64)
            return null;

        _spliceDepth++;

        try
        {
            return Resolve(quote, field, inProperty);
        }
        finally
        {
            _spliceDepth--;
        }
    }

    // `out __$field: $fieldType` for one field or property: the name and the type of the member are written in.
    private TemplateSyntax? ResolveParameter(TemplateSyntax node, TemplateField field, bool inProperty)
    {
        var properties = new List<KeyValuePair<string, SyntaxValue>>(node.Properties.Count);

        foreach (var pair in node.Properties)
        {
            if (pair.Key is "Separator" or "Kind")
                continue;

            if (ResolveValue(pair.Value, field, inProperty) is not { } value)
                return null;

            properties.Add(new KeyValuePair<string, SyntaxValue>(pair.Key, value));
        }

        var children = new List<TemplateSyntax>(node.Children.Count);

        foreach (var child in node.Children)
        {
            if (Resolve(child, field, inProperty) is not { } resolved)
                return null;

            children.Add(resolved);
        }

        return new TemplateSyntax(TemplateGraph.ParameterDeclarationKind, properties, children);
    }

    // The code of the rule that fits the type of the field, with `$value` standing for the subject. A rule of an array
    // field repeats per element, so a `$code` inside it applies to the element type. Null when no rule fits or the rule
    // has no graph, so the text path reports it.
    private TemplateSyntax? ApplyRule(TemplateSyntax code, TemplateField? field, bool inProperty)
    {
        if (field is null || context.Rules is not { } rules
                          || TemplateGraph.StringProperty(code, "Side") is not { } side
                          || Resolve(code.Children[1], field, inProperty) is not { } subject || !IsAtomic(subject)
                          || MixinRuleTemplate.Select(rules, side, field.TypeName, context.TargetKind,
                              context.TargetInterfaces, out var ambiguous) is not { Graph: { } graph } rule
                          || ambiguous)
            return null;

        var nested = rule.Types.Contains("*[]") && NameText.ArrayElementType(field.TypeName) is { } element
            ? field with { TypeName = element }
            : field;

        var saved = _value;
        _value = subject;

        try
        {
            return Resolve(graph, nested, inProperty);
        }
        finally
        {
            _value = saved;
        }
    }

    private TemplateSyntax? ResolveRuleExpression(TemplateSyntax node, TemplateField? field, bool inProperty)
    {
        var applied = ApplyRule(node, field, inProperty);

        // The text of a rule is put where the placeholder stood, so a result that holds an operator of its own would be
        // grouped differently than the tree says.
        return applied is not null && applied.Kind != TemplateGraph.BlockKind && IsAtomic(applied) ? applied : null;
    }

    // An expression that keeps its shape when its text is written between two operators: a name, a literal, an access
    // or a call. The arguments of a call stand in parentheses and cannot regroup.
    private static bool IsAtomic(TemplateSyntax node)
    {
        if (node.Kind == TemplateGraph.IdentifierKind || node.Kind == TemplateGraph.LiteralNodeKind)
            return true;

        if (node.Kind == TemplateGraph.BinaryKind)
            return TemplateGraph.StringProperty(node, "Operator") is "." or "::" && node.Children.All(IsAtomic);

        return (node.Kind == CallKind || node.Kind == IndexKind) && IsAtomic(node.Children[0]);
    }

    // `left + $fields(' + ", " + ') { body }` becomes `left + body0 + ", " + body1 + …`, a chain that nests to the left
    // like the text the text path writes. A type without fields or properties has nothing to join, and the member keeps
    // the text path.
    private TemplateSyntax? ResolveJoin(TemplateSyntax node)
    {
        var loop = node.Children[1];
        var isProperty = TemplateGraph.MemberKindOf(loop) == MixinMemberKindName.Property;
        var members = isProperty ? context.Properties : context.Fields;

        if (Resolve(node.Children[0], null, false) is not { } chain || members is not { Count: > 0 } fields
            || TemplateGraph.StringProperty(loop, "Operator") is not { } joiner
            || TemplateGraph.StringProperty(loop, "Separator") is not { } separator)
            return null;

        for (var index = 0; index < fields.Count; index++)
        {
            if (index > 0)
                chain = Join(joiner, chain, new TemplateSyntax(TemplateGraph.LiteralNodeKind,
                    [new KeyValuePair<string, SyntaxValue>("Value", new PrimitiveValue(separator))], []));

            foreach (var operand in Operands(loop.Children[1], joiner))
            {
                if (Resolve(operand, fields[index], isProperty) is not { } body)
                    return null;

                chain = Join(joiner, chain, body);
            }
        }

        return chain;
    }

    // The operands a body joins, in order: `"x=" + $code(text, $field)` is two, and the left nested chain they make with
    // the loop is the one the text path builds.
    private static IEnumerable<TemplateSyntax> Operands(TemplateSyntax body, string joiner)
    {
        if (joiner != "." && body.Kind == TemplateGraph.BinaryKind
                          && TemplateGraph.StringProperty(body, "Operator") == joiner)
        {
            foreach (var operand in Operands(body.Children[0], joiner))
                yield return operand;

            yield return body.Children[1];

            yield break;
        }

        yield return body;
    }

    private static TemplateSyntax Join(string joiner, TemplateSyntax left, TemplateSyntax right) =>
        new(TemplateGraph.BinaryKind, [new KeyValuePair<string, SyntaxValue>("Operator", new PrimitiveValue(joiner))],
            [left, right]);

    // A string that names placeholders becomes a literal with their text written in, the way the text path writes
    // them before it parses the string.
    private TemplateSyntax? ResolveString(TemplateSyntax node, TemplateField? field, bool inProperty)
    {
        if (node.Properties.FirstOrDefault(pair => pair.Key == "Parts").Value is not ListValue parts)
            return null;

        var text = new System.Text.StringBuilder();

        foreach (var item in parts.Items)
        {
            if (item is not PrimitiveValue { Value: string part })
                return null;

            if (part.Length == 0 || part[0] != TemplateGraph.MarkerPrefix)
            {
                text.Append(part);
                continue;
            }

            if (MarkerText(part, field, inProperty) is not { } value)
                return null;

            text.Append(value);
        }

        return new TemplateSyntax(TemplateGraph.LiteralNodeKind,
            [new KeyValuePair<string, SyntaxValue>("Value", new PrimitiveValue(text.ToString()))], []);
    }

    private string? MarkerText(string marker, TemplateField? field, bool inProperty) => marker[1] switch
    {
        'S' => context.Target,
        'F' => inProperty ? null : field?.Name,
        'T' => inProperty ? null : field?.TypeName,
        'P' => inProperty ? field?.Name : null,
        'Q' => inProperty ? field?.TypeName : null,
        'E' => field is null ? null : NameText.ArrayElementType(field.TypeName) ?? field.TypeName,
        'A' => ArgumentText(marker[3..]),
        _ => null
    };

    // The text of a type argument or an argument of the reference, for the ones that are a plain name or a number.
    private string? ArgumentText(string name)
    {
        if (context.TypeParameters.Contains(name))
            return context.TypeArguments.TryGetValue(name, out var typeArgument) ? TextOf(typeArgument) : null;

        return context.Arguments.TryGetValue(name, out var argument) ? TextOf(argument) : null;
    }

    private static string? TextOf(TemplateSyntax node)
    {
        if (node.Kind == TemplateGraph.IdentifierKind || node.Kind == TemplateGraph.SimpleTypeNameKind)
            return TemplateGraph.NameOf(node);

        return node.Kind == TemplateGraph.LiteralNodeKind
               && node.Properties.FirstOrDefault(pair => pair.Key == "Value").Value is PrimitiveValue { Value: { } value }
            ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)
            : null;
    }

    // `$name` in an expression: the argument's syntax, used as it is. The argument is written in the document of the
    // include, so placeholders of the mixin never apply to it. `$field`/`$property` inside a loop is the name of its
    // member.
    private TemplateSyntax? ResolvePlaceholder(TemplateSyntax node, TemplateField? field, bool inProperty)
    {
        var name = node.Children.FirstOrDefault(child => child.Kind == TemplateGraph.IdentifierKind) is { } identifier
            ? TemplateGraph.NameOf(identifier)
            : null;

        if (name is "field" or "property")
        {
            if (field is null || (name == "property") != inProperty)
                return null;

            return new TemplateSyntax(TemplateGraph.IdentifierKind,
                [new KeyValuePair<string, SyntaxValue>("Name", new PrimitiveValue(field.Name))], []);
        }

        if (name == "name")
        {
            if (context.Arguments.TryGetValue(name, out var nameArgument))
                return nameArgument;

            return field is null
                ? null
                : new TemplateSyntax(TemplateGraph.IdentifierKind,
                    [new KeyValuePair<string, SyntaxValue>("Name", new PrimitiveValue(field.Name))], []);
        }

        if (name == "value")
            return _value;

        // The type of the member as a name: a plain type is one name, anything else (an array, a generic type) is
        // written in a position the graph cannot take its text from.
        if (name is "fieldType" or "propertyType" or "elementType")
        {
            if (name == "fieldType" && inProperty || name == "propertyType" && !inProperty)
                return null;

            var text = TypeTextOf(name, field);

            return text is not null && IsPlainName(text) ? NewNode(TemplateGraph.IdentifierKind,
                [new KeyValuePair<string, SyntaxValue>("Name", new PrimitiveValue(text))]) : null;
        }

        return name is not null && context.Arguments.TryGetValue(name, out var argument) ? argument : null;
    }

    private TemplateSyntax? ResolveIdentifier(TemplateSyntax node, TemplateField? field, bool inProperty)
    {
        if (TemplateGraph.NameOf(node) is { } name)
        {
            // `__$field`, `With$property` or `Extra$name` names a local or a member after the member of the loop.
            var hasField = TemplateGraph.HasFieldPlaceholder(name);
            var hasProperty = TemplateGraph.HasPropertyPlaceholder(name);
            var hasName = TemplateGraph.HasNamePlaceholder(name);

            if (hasField || hasProperty || hasName)
            {
                if (hasField && (field is null || inProperty) || hasProperty && (field is null || !inProperty))
                    return null;

                var substituted = name;

                if ((hasField || hasProperty) && field is not null)
                {
                    substituted = inProperty
                        ? TemplateGraph.SubstituteProperty(substituted, field.Name)
                        : TemplateGraph.SubstituteField(substituted, field.Name);
                }

                if (hasName)
                {
                    if (NameReplacement(field, inProperty) is not { } replacement)
                        return null;

                    substituted = TemplateGraph.SubstituteName(substituted, replacement);
                }

                return substituted.Contains('$') ? null : ReplaceName(node, substituted);
            }

            if (name == "SELF")
                return ReplaceName(node, context.Target);

            // A type parameter written in an expression position, such as `T::new()`: the text path writes the type
            // argument there, which parses as an identifier when it is a plain name. A type parameter that was left
            // out and takes its default has no graph, so the member keeps the text path.
            if (context.TypeParameters.Contains(name))
            {
                return context.TypeArguments.TryGetValue(name, out var typeArgument)
                       && typeArgument.Kind == TemplateGraph.SimpleTypeNameKind
                    ? NewNode(TemplateGraph.IdentifierKind, typeArgument.Properties)
                    : null;
            }

            // `$name` in a name position, such as `func $member()`: the argument is a name.
            if (name.StartsWith('$') && name.Length > 1)
            {
                return context.Arguments.TryGetValue(name[1..], out var argument)
                       && argument.Kind == TemplateGraph.IdentifierKind
                    ? argument
                    : null;
            }

            // A placeholder inside a longer name, such as `__$field`, cannot be represented by one argument node.
            if (name.Contains('$'))
                return null;
        }

        return node;
    }

    private TemplateSyntax? ResolveTypeName(TemplateSyntax node, TemplateField? field, bool inProperty)
    {
        if (TemplateGraph.NameOf(node) is { } name)
        {
            if (name is "$fieldType" or "$propertyType" or "$elementType")
            {
                if (name == "$fieldType" && inProperty || name == "$propertyType" && !inProperty)
                    return null;

                return TypeNameOf(TypeTextOf(name[1..], field));
            }

            if (name == "SELF")
                return ReplaceName(node, context.Target);

            if (context.TypeParameters.Contains(name))
                return context.TypeArguments.TryGetValue(name, out var typeArgument) ? typeArgument : null;

            // `$name` in a type position, such as `-> $target`: the argument is a name expression, which becomes the
            // type name it is written as.
            if (name.StartsWith('$') && name.Length > 1)
            {
                if (!context.Arguments.TryGetValue(name[1..], out var argument))
                    return null;

                if (argument.Kind == TemplateGraph.IdentifierKind)
                    return NewNode(TemplateGraph.SimpleTypeNameKind, argument.Properties);

                return TemplateGraph.IsTypeName(argument) ? argument : null;
            }
        }

        return node;
    }

    private SyntaxValue? ResolveValue(SyntaxValue value, TemplateField? field, bool inProperty) => value switch
    {
        PrimitiveValue { Value: string text }
            when TemplateGraph.HasFieldPlaceholder(text) || TemplateGraph.HasPropertyPlaceholder(text)
                 || TemplateGraph.HasNamePlaceholder(text) =>
            SubstituteText(text, field, inProperty),
        NodeValue node => Resolve(node.Node, field, inProperty) is { } resolved ? new NodeValue(resolved) : null,
        ListValue list => ResolveList(list, field, inProperty),
        _ => value
    };

    // The text a `$name` placeholder of a loop or an argument stands for: the argument named `name` when the
    // reference passes one, otherwise the field or property of the loop.
    private string? NameReplacement(TemplateField? field, bool inProperty)
    {
        if (context.Arguments.TryGetValue("name", out var argument))
            return TextOf(argument);

        return field?.Name;
    }

    private SyntaxValue? SubstituteText(string text, TemplateField? field, bool inProperty)
    {
        var hasField = TemplateGraph.HasFieldPlaceholder(text);
        var hasProperty = TemplateGraph.HasPropertyPlaceholder(text);
        var hasName = TemplateGraph.HasNamePlaceholder(text);

        if (hasField && (field is null || inProperty) || hasProperty && (field is null || !inProperty))
            return null;

        var substituted = text;

        if ((hasField || hasProperty) && field is not null)
        {
            substituted = inProperty
                ? TemplateGraph.SubstituteProperty(substituted, field.Name)
                : TemplateGraph.SubstituteField(substituted, field.Name);
        }

        if (hasName)
        {
            if (NameReplacement(field, inProperty) is not { } replacement)
                return null;

            substituted = TemplateGraph.SubstituteName(substituted, replacement);
        }

        return substituted.Contains('$') ? null : new PrimitiveValue(substituted);
    }

    private SyntaxValue? ResolveList(ListValue list, TemplateField? field, bool inProperty)
    {
        var items = new List<SyntaxValue>(list.Items.Count);

        foreach (var item in list.Items)
        {
            if (ResolveValue(item, field, inProperty) is not { } resolved)
                return null;

            items.Add(resolved);
        }

        return list with { Items = items };
    }

    private static string? TypeTextOf(string placeholder, TemplateField? field) => placeholder switch
    {
        "fieldType" => field?.TypeName,
        "propertyType" => field?.TypeName,
        "elementType" => field is null ? null : NameText.ArrayElementType(field.TypeName) ?? field.TypeName,
        _ => null
    };

    private static bool IsPlainName(string text) =>
        text.Length > 0 && text.All(character => char.IsLetterOrDigit(character) || character == '_');

    // The type name of a type written as text: a plain name, or one array of a plain name.
    private static TemplateSyntax? TypeNameOf(string? text)
    {
        if (text is null)
            return null;

        if (IsPlainName(text))
            return NewNode(TemplateGraph.SimpleTypeNameKind,
                [new KeyValuePair<string, SyntaxValue>("Name", new PrimitiveValue(text))]);

        if (NameText.ArrayElementType(text) is { } element && IsPlainName(element))
        {
            return new TemplateSyntax(TemplateGraph.ArrayTypeNameKind,
                [new KeyValuePair<string, SyntaxValue>("Dimensions", new PrimitiveValue(1))],
                [NewNode(TemplateGraph.SimpleTypeNameKind,
                    [new KeyValuePair<string, SyntaxValue>("Name", new PrimitiveValue(element))])]);
        }

        return null;
    }

    private static TemplateSyntax ReplaceName(TemplateSyntax node, string name)
    {
        var properties = new List<KeyValuePair<string, SyntaxValue>>(node.Properties.Count);

        foreach (var pair in node.Properties)
        {
            properties.Add(pair.Key == "Name"
                ? new KeyValuePair<string, SyntaxValue>(pair.Key, new PrimitiveValue(name))
                : pair);
        }

        return new TemplateSyntax(node.Kind, properties, node.Children);
    }

    private static TemplateSyntax NewNode(string kind, IReadOnlyList<KeyValuePair<string, SyntaxValue>> properties) =>
        new(kind, properties, []);
}
