namespace Socordia.CodeAnalysis.AST.Expressions;

// One key of an `orderby` clause: `key [ascending | descending]`. The key is the only child.
public class OrderingClause : AstNode
{
    public OrderingClause(AstNode key, bool descending)
    {
        Children.Add(key);
        Properties.Set(nameof(Descending), descending);
    }

    public AstNode Key => Children[0];

    public bool Descending => Properties.GetOrDefault<bool>(nameof(Descending));
}
