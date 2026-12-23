namespace Socordia.CodeAnalysis.AST.Expressions;

public class MatchExpression : AstNode
{
    public MatchExpression(AstNode subject, IEnumerable<MatchArm> arms)
    {
        Children.Add(subject);
        Children.Add(arms);
    }

    public AstNode Subject => Children.First;
    public IReadOnlyList<MatchArm> Arms => Children.Skip(1).Cast<MatchArm>().ToList();
}
