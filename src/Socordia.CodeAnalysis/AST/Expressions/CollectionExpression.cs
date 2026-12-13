namespace Socordia.CodeAnalysis.AST.Expressions;

public class CollectionExpression : AstNode
{
    public CollectionExpression(List<AstNode> elements)
    {
        foreach (var element in elements)
        {
            Children.Add(element);
        }
    }

    public IEnumerable<AstNode> Elements => Children;
}