namespace Socordia.CodeAnalysis.AST;

// Walks the syntax tree in child order.
public static class AstTraversal
{
    // Every node below the given node, the node itself excluded.
    public static IEnumerable<AstNode> Descendants(AstNode node)
    {
        foreach (var child in node.Children)
        {
            if (child is null)
                continue;

            yield return child;

            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    // Every node at or below the given node, the node itself included.
    public static IEnumerable<AstNode> DescendantsAndSelf(AstNode node)
    {
        yield return node;

        foreach (var descendant in Descendants(node))
            yield return descendant;
    }
}
