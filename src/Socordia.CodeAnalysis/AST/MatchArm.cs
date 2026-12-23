using Socordia.CodeAnalysis.AST.Patterns;

namespace Socordia.CodeAnalysis.AST;

public class MatchArm : AstNode
{
    public MatchArm(Pattern pattern, AstNode? guard, AstNode body, bool isDefault = false)
    {
        Properties.Set(nameof(HasGuard), guard is not null);
        Properties.Set(nameof(IsDefault), isDefault);
        Children.Add(pattern);
        if (guard is not null)
        {
            Children.Add(guard);
        }
        Children.Add(body);
    }

    public bool HasGuard => Properties.GetOrDefault<bool>(nameof(HasGuard));
    public bool IsDefault => Properties.GetOrDefault<bool>(nameof(IsDefault));
    public Pattern Pattern => (Pattern)Children.First;
    public AstNode? Guard => HasGuard ? Children[1] : null;
    public AstNode Body => Children.Last;
}
