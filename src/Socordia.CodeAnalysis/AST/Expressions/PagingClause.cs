namespace Socordia.CodeAnalysis.AST.Expressions;

// `skip count` or `take count` of a query: the count is its only child. The kind tells which one it is.
public class PagingClause : AstNode
{
    public PagingClause(PagingKind kind, AstNode count)
    {
        Children.Add(count);
        Properties.Set(nameof(Kind), kind);
    }

    public PagingKind Kind => Properties.GetOrDefault<PagingKind>(nameof(Kind));

    public AstNode Count => Children[0];
}
