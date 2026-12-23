namespace Socordia.CodeAnalysis.AST.Patterns;

public class TuplePattern : Pattern
{
    public TuplePattern(IEnumerable<Pattern> elements)
    {
        Children.Add(elements);
    }

    public IReadOnlyList<Pattern> Elements => Children.Cast<Pattern>().ToList();
}
