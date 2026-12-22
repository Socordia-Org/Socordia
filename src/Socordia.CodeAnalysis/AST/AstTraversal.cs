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

    // Every node at or below the given node, the node itself included. A node is visited once, so a tree that
    // names a node twice - a bit field block, an enum's base type, a generated member - cannot make the walk run
    // forever.
    public static IEnumerable<AstNode> DescendantsAndSelfDistinct(AstNode node)
    {
        var seen = new HashSet<AstNode>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<AstNode>();
        pending.Push(node);

        while (pending.Count > 0)
        {
            var current = pending.Pop();

            if (!seen.Add(current))
                continue;

            yield return current;

            foreach (var child in current.Children)
            {
                if (child is not null)
                    pending.Push(child);
            }
        }
    }
}
