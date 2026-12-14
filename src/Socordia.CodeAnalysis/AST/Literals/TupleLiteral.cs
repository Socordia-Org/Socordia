namespace Socordia.CodeAnalysis.AST.Literals;

public class TupleLiteral : AstNode
{
    // The elements are the children, in order, as the elements of a collection are.
    public TupleLiteral(List<AstNode> elements)
    {
        foreach (var element in elements)
        {
            Children.Add(element);
        }
    }

    public IEnumerable<AstNode> Elements => Children;
}