using Socordia.CodeAnalysis.Mixins.Templates.Syntax;

namespace CompilerCompatibility.Tests;

// Finds the first place where two graphs of syntax differ, node by node, and names the path to it. A test that compares
// two trees reports this instead of a long text that differs somewhere in the middle.
public static class SyntaxTreeDiff
{
    private const string EmptyKind = "Socordia.CodeAnalysis.AST.EmptyNode";

    // Null when the trees are equal. Otherwise the path of the first difference and what each side holds there.
    public static string? FirstDifference(TemplateSyntax expected, TemplateSyntax actual) =>
        Compare(expected, actual, "$");

    private static string? Compare(TemplateSyntax expected, TemplateSyntax actual, string path)
    {
        if (expected.Kind != actual.Kind)
            return $"{path}: kind {expected.Kind} != {actual.Kind}";

        var properties = expected.Properties.Select(pair => pair.Key)
            .Union(actual.Properties.Select(pair => pair.Key)).ToList();

        foreach (var key in properties)
        {
            var left = expected.Properties.FirstOrDefault(pair => pair.Key == key).Value;
            var right = actual.Properties.FirstOrDefault(pair => pair.Key == key).Value;

            if (left is null || right is null)
                return $"{path}.{key}: {Show(left)} != {Show(right)}";

            if (!Equal(left, right))
                return $"{path}.{key}: {Show(left)} != {Show(right)}";
        }

        // An empty node stands for code that is not in the tree: a `$rule` block lives in the rules of a template, not in
        // the children of the block that holds it. Such nodes are left out on both sides.
        var expectedChildren = expected.Children.Where(child => child.Kind != EmptyKind).ToList();
        var actualChildren = actual.Children.Where(child => child.Kind != EmptyKind).ToList();

        if (expectedChildren.Count != actualChildren.Count)
            return $"{path}: {expectedChildren.Count} children != {actualChildren.Count} children";

        for (var index = 0; index < expectedChildren.Count; index++)
        {
            var difference = Compare(expectedChildren[index], actualChildren[index],
                $"{path}/{index}:{expectedChildren[index].Kind}");
            if (difference is not null)
                return difference;
        }

        return null;
    }

    // Two values are equal when they hold the same plain value, the same enum, the same list or the same node.
    private static bool Equal(SyntaxValue left, SyntaxValue right) => (left, right) switch
    {
        (PrimitiveValue a, PrimitiveValue b) => Equals(a.Value, b.Value),
        (EnumValue a, EnumValue b) => a == b,
        (NodeValue a, NodeValue b) => FirstDifference(a.Node, b.Node) is null,
        (ListValue a, ListValue b) => a.ElementType == b.ElementType && a.Items.Count == b.Items.Count
                                      && a.Items.Zip(b.Items).All(pair => Equal(pair.First, pair.Second)),
        _ => false
    };

    private static string Show(SyntaxValue? value) => value switch
    {
        null => "<missing>",
        PrimitiveValue primitive => primitive.Value is null ? "null" : $"'{primitive.Value}'",
        EnumValue enumValue => $"{enumValue.EnumType}.{enumValue.Member}",
        NodeValue node => $"<{node.Node.Kind}>",
        ListValue list => $"[{list.Items.Count} of {list.ElementType}]",
        _ => value.ToString() ?? string.Empty
    };
}
