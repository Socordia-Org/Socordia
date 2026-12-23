namespace Socordia.CodeAnalysis.AST.Patterns;

public class BindingPattern : Pattern
{
    public BindingPattern(Identifier name)
    {
        Children.Add(name);
    }

    public Identifier Name => (Identifier)Children.First;
}
