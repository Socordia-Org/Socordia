namespace Socordia.CodeAnalysis.AST.Patterns;

public class PropertySubpattern : Pattern
{
    public PropertySubpattern(Identifier name, Pattern pattern)
    {
        Children.Add(name);
        Children.Add(pattern);
    }

    public Identifier Name => (Identifier)Children[0];
    public Pattern Pattern => (Pattern)Children[1];
}
