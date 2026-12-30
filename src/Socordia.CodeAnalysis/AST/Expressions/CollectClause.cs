namespace Socordia.CodeAnalysis.AST.Expressions;

// `collect name`: a query result that materialises its results into a collection. The name says which collection, such as
// `list` or `array`. `collect dict (key, value)` has the key and the value as a tuple child, the key first.
public class CollectClause : AstNode
{
    public CollectClause(string kind, AstNode? pair = null)
    {
        Properties.Set(nameof(Kind), kind);
        if (pair is not null)
        {
            Children.Add(pair);
        }
    }

    public string Kind => Properties.GetOrThrow<string>(nameof(Kind));

    // The tuple of the key and the value of `collect dict`, or null for the other kinds.
    public AstNode? Pair => Children.Count > 0 ? Children[0] : null;
}