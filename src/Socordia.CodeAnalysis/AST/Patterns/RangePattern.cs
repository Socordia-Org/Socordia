namespace Socordia.CodeAnalysis.AST.Patterns;

public class RangePattern : Pattern
{
    public RangePattern(AstNode? start, AstNode? end, bool exclusiveEnd)
    {
        Properties.Set(nameof(HasStart), start is not null);
        Properties.Set(nameof(HasEnd), end is not null);
        Properties.Set(nameof(ExclusiveEnd), exclusiveEnd);
        Children.Add(start ?? new EmptyNode());
        Children.Add(end ?? new EmptyNode());
    }

    public bool HasStart => Properties.GetOrDefault<bool>(nameof(HasStart));
    public bool HasEnd => Properties.GetOrDefault<bool>(nameof(HasEnd));
    public bool ExclusiveEnd => Properties.GetOrDefault<bool>(nameof(ExclusiveEnd));
    public AstNode? Start => HasStart ? Children[0] : null;
    public AstNode? End => HasEnd ? Children[1] : null;
}
