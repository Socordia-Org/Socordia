using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// What a mixin member is instantiated for: the type that includes the mixin, and the syntax of the arguments the
// reference passes. An argument is a node of the document that writes the `includes` clause, so no argument text is
// rendered or parsed again.
public sealed record MixinInstantiationContext(
    string Target,
    IReadOnlyCollection<string> TypeParameters,
    IReadOnlyDictionary<string, TemplateSyntax> Arguments,
    IReadOnlyDictionary<string, TemplateSyntax> TypeArguments);

// Builds the syntax tree of a mixin member from its graph: `SELF` becomes the target type, a `$name` placeholder
// becomes the argument's syntax, and a type parameter becomes the type argument. When the graph names a placeholder
// the context has no node for (a default that was not written in the reference, an argument that is no simple name in
// a name position, ...), the instantiation reports failure, so the expander renders that member as text as before.
public sealed class MixinInstantiator(MixinInstantiationContext context)
{
    public bool TryInstantiate(TemplateSyntax graph, out AstNode node)
    {
        var resolved = Resolve(graph);

        node = resolved is null ? null! : SyntaxDecoder.Decode(resolved);

        return resolved is not null;
    }

    private TemplateSyntax? Resolve(TemplateSyntax node)
    {
        if (node.Kind == TemplateGraph.PlaceholderKind)
            return ResolvePlaceholder(node);

        if (node.Kind == TemplateGraph.IdentifierKind)
            return ResolveIdentifier(node);

        if (node.Kind == TemplateGraph.SimpleTypeNameKind)
            return ResolveTypeName(node);

        var properties = new List<KeyValuePair<string, SyntaxValue>>(node.Properties.Count);

        foreach (var pair in node.Properties)
        {
            if (ResolveValue(pair.Value) is not { } value)
                return null;

            properties.Add(new KeyValuePair<string, SyntaxValue>(pair.Key, value));
        }

        var children = new List<TemplateSyntax>(node.Children.Count);

        foreach (var child in node.Children)
        {
            if (Resolve(child) is not { } resolved)
                return null;

            children.Add(resolved);
        }

        return new TemplateSyntax(node.Kind, properties, children);
    }

    // `$name` in an expression: the argument's syntax, used as it is. The argument is written in the document of the
    // include, so placeholders of the mixin never apply to it.
    private TemplateSyntax? ResolvePlaceholder(TemplateSyntax node)
    {
        var name = node.Children.FirstOrDefault(child => child.Kind == TemplateGraph.IdentifierKind) is { } identifier
            ? TemplateGraph.NameOf(identifier)
            : null;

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

    private SyntaxValue? ResolveValue(SyntaxValue value) => value switch
    {
        NodeValue node => Resolve(node.Node) is { } resolved ? new NodeValue(resolved) : null,
        ListValue list => ResolveList(list),
        _ => value
    };

    private SyntaxValue? ResolveList(ListValue list)
    {
        var items = new List<SyntaxValue>(list.Items.Count);

        foreach (var item in list.Items)
        {
            if (ResolveValue(item) is not { } resolved)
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
