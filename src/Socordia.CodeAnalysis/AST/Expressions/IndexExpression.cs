namespace Socordia.CodeAnalysis.AST.Expressions;

// The element access `arr[i]` or `arr[i, j]`.
public class IndexExpression : AstNode
{
    public IndexExpression(AstNode array, List<AstNode> indices)
    {
        Children.Add(array);
        foreach (var index in indices)
        {
            Children.Add(index);
        }
    }

    public AstNode Array => Children[0];
    public IEnumerable<AstNode> Indices => Children.Skip(1);
}
