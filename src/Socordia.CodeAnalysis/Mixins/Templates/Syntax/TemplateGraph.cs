using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// What a graph of a mixin member can be built from, and what the expansion treats as a placeholder inside it.
public static class TemplateGraph
{
    public static readonly string PlaceholderKind = typeof(Placeholder).FullName!;
    public static readonly string IdentifierKind = typeof(Identifier).FullName!;
    public static readonly string SimpleTypeNameKind = typeof(SimpleTypeName).FullName!;
    public static readonly string FieldLoopKind = typeof(FieldLoop).FullName!;
    public static readonly string FieldLoopExpressionKind = typeof(FieldLoopExpression).FullName!;
    public static readonly string BinaryKind = typeof(BinaryOperatorExpression).FullName!;
    private static readonly string CallKind = typeof(CallExpression).FullName!;

    public static readonly string LiteralNodeKind = typeof(LiteralNode).FullName!;

    // A string that names a placeholder: its `Parts` are plain text, and a marker is a part that starts with
    // `MarkerPrefix` and then names the placeholder: `S` for SELF, `F` for `$field`, `T` for `$fieldType`, `E` for
    // `$elementType` and `A:name` for a parameter or type parameter of the mixin.
    public const string StringKind = "MixinString";
    public const char MarkerPrefix = '\u0001';
    private static readonly string InterpolatedStringKind = typeof(InterpolatedStringExpression).FullName!;
    private static readonly string TypeNameNamespace = typeof(TypeName).Namespace + ".";

    // The placeholders the text path fills in from the fields and the rules of the mixin, or that the parser skips.
    // They are never arguments of a mixin, so a member that names one of them cannot be built from the graph.
    private static readonly HashSet<string> SpecialPlaceholders = new(StringComparer.Ordinal)
    {
        "fields", "field", "fieldType", "elementType", "value", "code"
    };

    // True when the graph keeps every placeholder and none of them stands inside a string, a `$fields` block or a
    // `$code` placeholder that the parser skipped. Only then can the member be built from the graph instead of text.
    public static bool IsUsable(TemplateSyntax node, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters, bool inLoop = false)
    {
        if (node.Kind == StringKind)
            return StringUsable(node, parameters, typeParameters, inLoop);

        if (node.Kind == FieldLoopKind)
        {
            // A loop inside a loop has no field of its own to stand for, and a separator belongs to the expression
            // form, which the parser does not read as a loop.
            return !inLoop && StringProperty(node, "Separator") is { Length: 0 }
                           && node.Children.All(child => IsUsable(child, parameters, typeParameters, true));
        }

        // The expression loop is only usable as the right operand of its own operator, which `BinaryUsable` checks. Seen
        // anywhere else, it stands where the text path would join it differently.
        if (node.Kind == FieldLoopExpressionKind)
            return false;

        if (node.Kind == BinaryKind && IsLoopOperand(node))
            return !inLoop && IsUsable(node.Children[0], parameters, typeParameters, inLoop)
                           && SimpleBody(node.Children[1].Children[1], parameters, typeParameters);

        if (node.Kind == PlaceholderKind)
        {
            var name = node.Children.FirstOrDefault(child => child.Kind == IdentifierKind) is { } identifier
                ? NameOf(identifier)
                : null;

            if (name == "field")
                return inLoop;

            return name is not null && parameters.Contains(name) && !SpecialPlaceholders.Contains(name);
        }

        if (node.Kind == IdentifierKind)
            return IdentifierUsable(NameOf(node), parameters, typeParameters);

        if (node.Kind == SimpleTypeNameKind)
            return TypeNameUsable(NameOf(node), parameters, typeParameters);

        if (node.Kind == LiteralNodeKind)
        {
            // A literal is plain text in the graph, so a placeholder inside it would never be seen as one.
            return StringProperty(node, "Value") is not { } text
                   || MixinFragmenter.Fragmentize(text, parameters, typeParameters: typeParameters)
                       .All(fragment => fragment is TemplateLiteral);
        }

        // An interpolated string is refused as a whole: the parser keeps its parts as text and holes, not as the
        // placeholder the text path reads.
        if (node.Kind == InterpolatedStringKind)
            return false;

        foreach (var pair in node.Properties)
        {
            if (!ValueUsable(pair.Value, parameters, typeParameters, inLoop))
                return false;
        }

        foreach (var child in node.Children)
        {
            if (!IsUsable(child, parameters, typeParameters, inLoop))
                return false;
        }

        return true;
    }

    // `left + $fields(' + ", " + ') { body }`: a binary node whose right operand is the loop of the same operator.
    public static bool IsLoopOperand(TemplateSyntax node) =>
        node.Children is [_, { Kind: var kind } loop] && kind == FieldLoopExpressionKind
        && StringProperty(loop, "Operator") is { } loopOperator && StringProperty(node, "Operator") == loopOperator;

    // A body the join can append without its grouping mattering: a tree does not keep a parenthesis, so `a + (b + c)`
    // and `a + b + c` look alike, and only a body that holds no operator of its own cannot differ. A member access is
    // no operator that groups, so `$field.Name` is still simple.
    private static bool SimpleBody(TemplateSyntax body, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters)
    {
        if (body.Kind == BinaryKind && StringProperty(body, "Operator") is not ".")
            return false;

        if (body.Kind == BinaryKind || body.Kind == CallKind)
            return body.Children.All(child => SimpleBody(child, parameters, typeParameters));

        return body.Kind == PlaceholderKind || body.Kind == IdentifierKind || body.Kind == LiteralNodeKind
               || body.Kind == StringKind
            ? IsUsable(body, parameters, typeParameters, true)
            : false;
    }

    public static string? NameOf(TemplateSyntax node) => StringProperty(node, "Name");

    public static bool IsTypeName(TemplateSyntax node) =>
        node.Kind.StartsWith(TypeNameNamespace, StringComparison.Ordinal);

    private static bool IdentifierUsable(string? name, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters)
    {
        if (name is null)
            return true;

        if (name == "SELF" || typeParameters.Contains(name))
            return true;

        if (name.StartsWith('$') && name.Length > 1)
            return parameters.Contains(name[1..]);

        return !name.Contains('$');
    }

    private static bool TypeNameUsable(string? name, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters)
    {
        if (name is null)
            return true;

        if (name == "SELF" || typeParameters.Contains(name))
            return true;

        if (name.StartsWith('$') && name.Length > 1)
            return parameters.Contains(name[1..]);

        return !name.Contains('$');
    }

    private static bool ValueUsable(SyntaxValue value, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters, bool inLoop) => value switch
    {
        NodeValue node => IsUsable(node.Node, parameters, typeParameters, inLoop),
        ListValue list => list.Items.All(item => ValueUsable(item, parameters, typeParameters, inLoop)),
        _ => true
    };

    // The markers of a string have to name something the instantiator can write: the field markers need a loop, and a
    // parameter marker needs a parameter or type parameter of the mixin.
    private static bool StringUsable(TemplateSyntax node, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters, bool inLoop)
    {
        if (node.Properties.FirstOrDefault(pair => pair.Key == "Parts").Value is not ListValue list)
            return false;

        foreach (var item in list.Items)
        {
            if (item is not PrimitiveValue { Value: string part })
                return false;

            if (part.Length == 0 || part[0] != MarkerPrefix)
                continue;

            var usable = part.Length > 1 && part[1] switch
            {
                'S' => true,
                'F' or 'T' or 'E' => inLoop,
                'A' => part.Length > 3 && (parameters.Contains(part[3..]) || typeParameters.Contains(part[3..])),
                _ => false
            };

            if (!usable)
                return false;
        }

        return true;
    }

    public static int CountLoops(TemplateSyntax node) =>
        (node.Kind == FieldLoopKind || node.Kind == FieldLoopExpressionKind ? 1 : 0) + node.Children.Sum(CountLoops);

    public static string? StringProperty(TemplateSyntax node, string key) =>
        node.Properties.FirstOrDefault(pair => pair.Key == key).Value is PrimitiveValue { Value: string text }
            ? text
            : null;
}
