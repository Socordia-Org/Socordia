namespace Socordia.CodeAnalysis.AST.Expressions;

public class AwaitExpression : AstNode
{
    public AwaitExpression(AstNode operand)
    {
        Children.Add(operand);
    }

    public AstNode Operand => Children.First;
}
