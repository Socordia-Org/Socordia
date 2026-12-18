namespace Socordia.CodeAnalysis.AST.Expressions;

// `condition ? whenTrue : whenFalse`. The condition is the first child, then the two values.
public class TernaryExpression : AstNode
{
    public TernaryExpression(AstNode condition, AstNode whenTrue, AstNode whenFalse)
    {
        Children.Add(condition);
        Children.Add(whenTrue);
        Children.Add(whenFalse);
    }

    public AstNode Condition => Children[0];
    public AstNode WhenTrue => Children[1];
    public AstNode WhenFalse => Children[2];
}
