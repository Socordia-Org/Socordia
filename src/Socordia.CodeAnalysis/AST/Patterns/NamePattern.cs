using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Patterns;

// A bare name in a pattern position. It may be a type or, when no type with that name exists, a constant.
public class NamePattern : Pattern
{
    public NamePattern(TypeName name)
    {
        Children.Add(name);
    }

    public TypeName Name => (TypeName)Children.First;
}
