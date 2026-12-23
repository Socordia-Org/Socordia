using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Patterns;

public class PositionalPattern : Pattern
{
    public PositionalPattern(TypeName type, IEnumerable<Pattern> elements)
    {
        Children.Add(type);
        Children.Add(elements);
    }

    public TypeName Type => (TypeName)Children.First;
    public IReadOnlyList<Pattern> Elements => Children.Skip(1).Cast<Pattern>().ToList();
}
