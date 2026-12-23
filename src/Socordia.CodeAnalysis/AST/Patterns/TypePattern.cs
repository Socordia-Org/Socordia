using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Patterns;

public class TypePattern : Pattern
{
    public TypePattern(TypeName type, Identifier? binding)
    {
        Children.Add(type);
        if (binding is not null)
        {
            Children.Add(binding);
        }
    }

    public TypeName Type => (TypeName)Children.First;
    public Identifier? Binding => Children.Count > 1 ? (Identifier)Children[1] : null;
}
