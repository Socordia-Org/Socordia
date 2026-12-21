namespace Socordia.CodeAnalysis.AST.Expressions;

public class SpreadExpression : AstNode
{
    public SpreadExpression(AstNode source)
    {
        Children.Add(source);
    }

    public AstNode Source => Children.First;
}
