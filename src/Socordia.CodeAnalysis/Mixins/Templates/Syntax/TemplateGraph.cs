using System.Text.RegularExpressions;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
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
    public static readonly string RuleCodeKind = typeof(RuleCode).FullName!;
    public static readonly string FieldLoopParameterKind = typeof(FieldLoopParameter).FullName!;
    public static readonly string ParameterDeclarationKind = typeof(ParameterDeclaration).FullName!;
    public static readonly string BlockKind = typeof(Block).FullName!;
    public static readonly string ImplementationKind = typeof(ImplementationDeclaration).FullName!;
    public static readonly string EmptyNodeKind = typeof(EmptyNode).FullName!;
    public static readonly string ArrayTypeNameKind = typeof(ArrayTypeName).FullName!;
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

    // `$field` as a whole word, so `$fields` and `$fieldType` are not taken for it.
    private static readonly Regex FieldPlaceholder = new(@"\$field(?![A-Za-z0-9_])", RegexOptions.Compiled);

    public static bool HasFieldPlaceholder(string text) => FieldPlaceholder.IsMatch(text);

    public static string SubstituteField(string text, string fieldName) =>
        FieldPlaceholder.Replace(text, _ => fieldName);

    // True when the graph keeps every placeholder and none of them stands inside a string, a `$fields` block or a
    // `$code` placeholder that the parser skipped. Only then can the member be built from the graph instead of text.
    // `inRule` is true for the code of a `$rule`, where `$value` stands for the subject of the `$code` placeholder.
    public static bool IsUsable(TemplateSyntax node, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters, bool inLoop = false, bool inRule = false)
    {
        if (node.Kind == StringKind)
            return StringUsable(node, parameters, typeParameters, inLoop);

        if (node.Kind == FieldLoopKind)
        {
            // A loop inside a loop has no field of its own to stand for, and a separator belongs to the expression
            // form, which the parser does not read as a loop.
            return !inLoop && StringProperty(node, "Separator") is { Length: 0 }
                           && node.Children.All(child => IsUsable(child, parameters, typeParameters, true, inRule));
        }

        // The parameter list repeats one parameter per field: its name and type name the field.
        if (node.Kind == FieldLoopParameterKind)
        {
            return !inLoop
                   && node.Properties.All(pair => ValueUsable(pair.Value, parameters, typeParameters, true, inRule))
                   && node.Children.All(child => IsUsable(child, parameters, typeParameters, true, inRule));
        }

        // `$code(side, subject)` stands for the code of a rule, so it needs the field of a loop. The first child is the
        // name of the placeholder.
        if (node.Kind == RuleCodeKind)
            return inLoop && IsUsable(node.Children[1], parameters, typeParameters, inLoop, inRule);

        // The expression loop is only usable as the right operand of its own operator, which `BinaryUsable` checks. Seen
        // anywhere else, it stands where the text path would join it differently.
        if (node.Kind == FieldLoopExpressionKind)
            return false;

        if (node.Kind == BinaryKind && IsLoopOperand(node))
            return !inLoop && IsUsable(node.Children[0], parameters, typeParameters, inLoop, inRule)
                           && SimpleBody(node.Children[1].Children[1], StringProperty(node, "Operator"), parameters,
                               typeParameters);

        if (node.Kind == PlaceholderKind)
        {
            var name = node.Children.FirstOrDefault(child => child.Kind == IdentifierKind) is { } identifier
                ? NameOf(identifier)
                : null;

            if (name == "field" || name == "fieldType" || name == "elementType")
                return inLoop;

            if (name == "value")
                return inRule;

            return name is not null && parameters.Contains(name) && !SpecialPlaceholders.Contains(name);
        }

        if (node.Kind == IdentifierKind)
            return IdentifierUsable(NameOf(node), parameters, typeParameters, inLoop);

        if (node.Kind == SimpleTypeNameKind)
            return TypeNameUsable(NameOf(node), parameters, typeParameters, inLoop);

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
            if (!ValueUsable(pair.Value, parameters, typeParameters, inLoop, inRule))
                return false;
        }

        foreach (var child in node.Children)
        {
            if (!IsUsable(child, parameters, typeParameters, inLoop, inRule))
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
    // no operator that groups, so `$field.Name` is still simple. A chain of the joiner itself (`"x=" + $code(text, $field)`)
    // is read as the operands it joins; `joiner` is null below a member access or a call, where a chain would be grouped.
    private static bool SimpleBody(TemplateSyntax body, string? joiner, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters)
    {
        if (body.Kind == BinaryKind && joiner is not null && joiner != "." && StringProperty(body, "Operator") == joiner)
        {
            // The right operand of a chain is never a chain of its own: that is how a parenthesis would show.
            var right = body.Children[1];

            return !(right.Kind == BinaryKind && StringProperty(right, "Operator") == joiner)
                   && SimpleBody(body.Children[0], joiner, parameters, typeParameters)
                   && SimpleBody(right, joiner, parameters, typeParameters);
        }

        if (body.Kind == BinaryKind && StringProperty(body, "Operator") is not ".")
            return false;

        if (body.Kind == BinaryKind || body.Kind == CallKind)
            return body.Children.All(child => SimpleBody(child, null, parameters, typeParameters));

        return body.Kind == PlaceholderKind || body.Kind == IdentifierKind || body.Kind == LiteralNodeKind
               || body.Kind == StringKind || body.Kind == RuleCodeKind
            ? IsUsable(body, parameters, typeParameters, true)
            : false;
    }

    public static string? NameOf(TemplateSyntax node) => StringProperty(node, "Name");

    public static bool IsTypeName(TemplateSyntax node) =>
        node.Kind.StartsWith(TypeNameNamespace, StringComparison.Ordinal);

    private static bool IdentifierUsable(string? name, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters, bool inLoop)
    {
        if (name is null)
            return true;

        // `__$field` names a local after the field of the loop.
        if (HasFieldPlaceholder(name))
            return inLoop && !SubstituteField(name, string.Empty).Contains('$');

        if (name == "SELF" || typeParameters.Contains(name))
            return true;

        if (name.StartsWith('$') && name.Length > 1)
            return parameters.Contains(name[1..]);

        return !name.Contains('$');
    }

    private static bool TypeNameUsable(string? name, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters, bool inLoop)
    {
        if (name is null)
            return true;

        if (name is "$fieldType" or "$elementType")
            return inLoop;

        if (name == "SELF" || typeParameters.Contains(name))
            return true;

        if (name.StartsWith('$') && name.Length > 1)
            return parameters.Contains(name[1..]);

        return !name.Contains('$');
    }

    private static bool ValueUsable(SyntaxValue value, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters, bool inLoop, bool inRule = false) => value switch
    {
        NodeValue node => IsUsable(node.Node, parameters, typeParameters, inLoop, inRule),
        ListValue list => list.Items.All(item => ValueUsable(item, parameters, typeParameters, inLoop, inRule)),
        PrimitiveValue { Value: string text } => inLoop || !HasFieldPlaceholder(text),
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
        (node.Kind == FieldLoopKind || node.Kind == FieldLoopExpressionKind || node.Kind == FieldLoopParameterKind
            ? 1
            : 0) + node.Children.Sum(CountLoops);

    public static int CountRuleCodes(TemplateSyntax node) =>
        (node.Kind == RuleCodeKind ? 1 : 0) + node.Children.Sum(CountRuleCodes);

    public static string? StringProperty(TemplateSyntax node, string key) =>
        node.Properties.FirstOrDefault(pair => pair.Key == key).Value is PrimitiveValue { Value: string text }
            ? text
            : null;
}
