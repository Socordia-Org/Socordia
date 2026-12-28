namespace Socordia.CodeAnalysis.AST.Expressions;

// `group element by key`: the result of a query that groups its elements. The element and the key are its children.
public class GroupClause : AstNode
{
    public GroupClause(AstNode element, AstNode key)
    {
        Children.Add(element);
        Children.Add(key);
    }

    public AstNode Element => Children[0];
    public AstNode Key => Children[1];
}
