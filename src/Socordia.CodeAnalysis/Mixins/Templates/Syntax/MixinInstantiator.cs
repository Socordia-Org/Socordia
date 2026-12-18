using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// What a mixin member is instantiated for: the type that includes the mixin, and the syntax of the arguments the
// reference passes. An argument is a node of the document that writes the `includes` clause, so no argument text is
// rendered or parsed again.
public sealed record MixinInstantiationContext(
    string Target,
    IReadOnlyCollection<string> TypeParameters,
    IReadOnlyDictionary<string, TemplateSyntax> Arguments,
    IReadOnlyDictionary<string, TemplateSyntax> TypeArguments,
    IReadOnlyList<TemplateField>? Fields = null);

// Builds the syntax tree of a mixin member from its graph: `SELF` becomes the target type, a `$name` placeholder
// becomes the argument's syntax, and a type parameter becomes the type argument. When the graph names a placeholder
// the context has no node for (a default that was not written in the reference, an argument that is no simple name in
// a name position, ...), the instantiation reports failure, so the expander renders that member as text as before.
public sealed class MixinInstantiator(MixinInstantiationContext context)
{
    public bool TryInstantiate(TemplateSyntax graph, out AstNode node)
    {
        var resolved = Resolve(graph, null);

        node = resolved is null ? null! : SyntaxDecoder.Decode(resolved);

        return resolved is not null;
    }

    // `field` is the field of the loop the node stands in, or null outside a loop.
    private TemplateSyntax? Resolve(TemplateSyntax node, TemplateField? field)
    {
        if (node.Kind == TemplateGraph.FieldLoopKind)
            return null;

        if (node.Kind == TemplateGraph.StringKind)
            return ResolveString(node, field);

        if (node.Kind == TemplateGraph.BinaryKind && TemplateGraph.IsLoopOperand(node))
            return field is null ? ResolveJoin(node) : null;

        if (node.Kind == TemplateGraph.PlaceholderKind)
            return ResolvePlaceholder(node, field);

        if (node.Kind == TemplateGraph.IdentifierKind)
            return ResolveIdentifier(node);

        if (node.Kind == TemplateGraph.SimpleTypeNameKind)
            return ResolveTypeName(node);

        var properties = new List<KeyValuePair<string, SyntaxValue>>(node.Properties.Count);

        foreach (var pair in node.Properties)
        {
            if (ResolveValue(pair.Value, field) is not { } value)
                return null;

            properties.Add(new KeyValuePair<string, SyntaxValue>(pair.Key, value));
        }

        var children = new List<TemplateSyntax>(node.Children.Count);

        foreach (var child in node.Children)
        {
            // A loop stands once per field, in the place of the loop node, so its statements become children of the
            // loop's parent.
            if (child.Kind == TemplateGraph.FieldLoopKind)
            {
                if (field is not null || context.Fields is not { } fields)
                    return null;

                foreach (var current in fields)
                {
                    foreach (var statement in child.Children)
                    {
                        if (Resolve(statement, current) is not { } resolvedStatement)
                            return null;

                        children.Add(resolvedStatement);
                    }
                }

                continue;
            }

            if (Resolve(child, field) is not { } resolved)
                return null;

            children.Add(resolved);
        }

        return new TemplateSyntax(node.Kind, properties, children);
    }

    // `left + $fields(' + ", " + ') { body }` becomes `left + body0 + ", " + body1 + …`, a chain that nests to the left
    // like the text the text path writes. A type without fields has nothing to join, and the member keeps the text path.
    private TemplateSyntax? ResolveJoin(TemplateSyntax node)
    {
        var loop = node.Children[1];

        if (Resolve(node.Children[0], null) is not { } chain || context.Fields is not { Count: > 0 } fields
            || TemplateGraph.StringProperty(loop, "Operator") is not { } joiner
            || TemplateGraph.StringProperty(loop, "Separator") is not { } separator)
            return null;

        for (var index = 0; index < fields.Count; index++)
        {
            if (index > 0)
                chain = Join(joiner, chain, new TemplateSyntax(TemplateGraph.LiteralNodeKind,
                    [new KeyValuePair<string, SyntaxValue>("Value", new PrimitiveValue(separator))], []));

            if (Resolve(loop.Children[1], fields[index]) is not { } body)
                return null;

            chain = Join(joiner, chain, body);
        }

        return chain;
    }

    private static TemplateSyntax Join(string joiner, TemplateSyntax left, TemplateSyntax right) =>
        new(TemplateGraph.BinaryKind, [new KeyValuePair<string, SyntaxValue>("Operator", new PrimitiveValue(joiner))],
            [left, right]);

    // A string that names placeholders becomes a literal with their text written in, the way the text path writes
    // them before it parses the string.
    private TemplateSyntax? ResolveString(TemplateSyntax node, TemplateField? field)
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

            if (MarkerText(part, field) is not { } value)
                return null;

            text.Append(value);
        }

        return new TemplateSyntax(TemplateGraph.LiteralNodeKind,
            [new KeyValuePair<string, SyntaxValue>("Value", new PrimitiveValue(text.ToString()))], []);
    }

    private string? MarkerText(string marker, TemplateField? field) => marker[1] switch
    {
        'S' => context.Target,
        'F' => field?.Name,
        'T' => field?.TypeName,
        'E' => field is null ? null : ArrayElementOf(field.TypeName) ?? field.TypeName,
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

    private static string? ArrayElementOf(string typeName) =>
        typeName.EndsWith("[]", StringComparison.Ordinal) && !typeName.Contains(',') ? typeName[..^2] : null;

    // `$name` in an expression: the argument's syntax, used as it is. The argument is written in the document of the
    // include, so placeholders of the mixin never apply to it. `$field` inside a loop is the name of its field.
    private TemplateSyntax? ResolvePlaceholder(TemplateSyntax node, TemplateField? field)
    {
        var name = node.Children.FirstOrDefault(child => child.Kind == TemplateGraph.IdentifierKind) is { } identifier
            ? TemplateGraph.NameOf(identifier)
            : null;

        if (name == "field")
        {
            return field is null
                ? null
                : new TemplateSyntax(TemplateGraph.IdentifierKind,
                    [new KeyValuePair<string, SyntaxValue>("Name", new PrimitiveValue(field.Name))], []);
        }

        return name is not null && context.Arguments.TryGetValue(name, out var argument) ? argument : null;
    }

    private TemplateSyntax? ResolveIdentifier(TemplateSyntax node)
    {
        if (TemplateGraph.NameOf(node) is { } name)
        {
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

    private TemplateSyntax? ResolveTypeName(TemplateSyntax node)
    {
        if (TemplateGraph.NameOf(node) is { } name)
        {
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

    private SyntaxValue? ResolveValue(SyntaxValue value, TemplateField? field) => value switch
    {
        NodeValue node => Resolve(node.Node, field) is { } resolved ? new NodeValue(resolved) : null,
        ListValue list => ResolveList(list, field),
        _ => value
    };

    private SyntaxValue? ResolveList(ListValue list, TemplateField? field)
    {
        var items = new List<SyntaxValue>(list.Items.Count);

        foreach (var item in list.Items)
        {
            if (ResolveValue(item, field) is not { } resolved)
                return null;

            items.Add(resolved);
        }

        return list with { Items = items };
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
