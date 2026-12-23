namespace Socordia.CodeAnalysis.AST.Patterns;

public class ConstantPattern : Pattern
{
    public ConstantPattern(AstNode value)
    {
        Children.Add(value);
    }

    public AstNode Value => Children.First;
}
