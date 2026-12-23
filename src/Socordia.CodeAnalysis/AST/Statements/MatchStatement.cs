namespace Socordia.CodeAnalysis.AST.Statements;

public class MatchStatement : AstNode
{
    public MatchStatement(AstNode subject, IEnumerable<MatchArm> cases)
    {
        Children.Add(subject);
        Children.Add(cases);
    }

    public AstNode Subject => Children.First;
    public IReadOnlyList<MatchArm> Cases => Children.Skip(1).Cast<MatchArm>().ToList();
}
