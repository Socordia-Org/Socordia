using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Expressions;

// `collect name`: a query result that materialises its results into a collection. Standard kinds retain their spelling;
// custom collections carry the parsed type name for semantic resolution.
public class CollectClause : AstNode
{
    public CollectClause(string kind, AstNode? pair = null, TypeName? type = null)
    {
        Properties.Set(nameof(Kind), kind);
        Properties.Set(nameof(HasType), type is not null);
        if (type is not null)
            Children.Add(type);
        if (pair is not null)
            Children.Add(pair);
    }

    public string Kind => Properties.GetOrThrow<string>(nameof(Kind));
    private bool HasType => Properties.GetOrDefault<bool>(nameof(HasType));
    public TypeName? Type => HasType ? (TypeName)Children[0] : null;
    // The tuple of the key and value for `collect dict`, or null for custom and standard forms.
    public AstNode? Pair => Children.Count > (HasType ? 1 : 0) ? Children[HasType ? 1 : 0] : null;
}