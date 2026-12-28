namespace Socordia.CodeAnalysis.AST.Expressions;

// `collect name`: a query result that materialises its results into a collection. The name says which collection, such as
// `list` or `array`.
public class CollectClause : AstNode
{
    public CollectClause(string kind)
    {
        Properties.Set(nameof(Kind), kind);
    }

    public string Kind => Properties.GetOrThrow<string>(nameof(Kind));
}
