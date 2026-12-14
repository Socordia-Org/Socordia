using Socordia.CodeAnalysis.AST;

namespace Socordia.LSP.Analysis;

// Helpers shared by the standard rules.
public static class RuleSupport
{
    // Every node below the given node, the node included. A node is visited once, so a tree that names a node twice -
    // a bit field block, an enum's base type, a generated member - cannot make the walk run forever.
    public static IEnumerable<AstNode> Descendants(AstNode node)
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

    // The offset of the start of the line that contains the given offset.
    public static int LineStart(string text, int offset)
    {
        var index = offset;
        while (index > 0 && text[index - 1] != '\n')
            index--;
        return index;
    }

    // The offset just past the line break that follows the given offset, so a whole line can be removed.
    public static int LineEndIncludingBreak(string text, int offset)
    {
        var end = offset;
        while (end < text.Length && (text[end] == '\r' || text[end] == '\n'))
            end++;
        return end;
    }
}