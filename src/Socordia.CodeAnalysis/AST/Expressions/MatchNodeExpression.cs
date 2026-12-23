namespace Socordia.CodeAnalysis.AST.Expressions;

// `match_node(<subject>) { <pattern> => <expression>, ... }`: compile-time pattern matching on macro arguments.
public class MatchNodeExpression : AstNode
{
    public MatchNodeExpression(AstNode subject, IEnumerable<MatchArm> arms)
    {
        Children.Add(subject);
        Children.Add(arms);
    }

    public AstNode Subject => Children.First;
    public IReadOnlyList<MatchArm> Arms => Children.Skip(1).Cast<MatchArm>().ToList();
}
