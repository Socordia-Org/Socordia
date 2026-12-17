namespace Socordia.CodeAnalysis.AST.Expressions;

// A call of a value that a call returned, such as `make()(2, 3)`. The callee is the first child, the arguments follow.
public class InvokeExpression : AstNode
{
    public InvokeExpression(AstNode callee, List<AstNode> arguments)
    {
        Children.Add(callee);
        foreach (var argument in arguments)
        {
            Children.Add(argument);
        }
    }

    public AstNode Callee => Children[0];
    public IEnumerable<AstNode> Arguments => Children.Skip(1);
}
