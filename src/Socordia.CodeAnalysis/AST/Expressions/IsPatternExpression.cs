using Socordia.CodeAnalysis.AST.Patterns;

namespace Socordia.CodeAnalysis.AST.Expressions;

// `<expression> is <pattern>`. The result is a bool. A variable bound by the pattern is available in the true branch of
// the `if` that tests this expression.
public class IsPatternExpression : AstNode
{
    public IsPatternExpression(AstNode subject, Pattern pattern)
    {
        Children.Add(subject);
        Children.Add(pattern);
    }

    public AstNode Subject => Children[0];
    public Pattern Pattern => (Pattern)Children[1];
}
