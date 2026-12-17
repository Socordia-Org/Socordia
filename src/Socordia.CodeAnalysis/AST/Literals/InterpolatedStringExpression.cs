namespace Socordia.CodeAnalysis.AST.Literals;

// A string with at least one hole, such as `"sum: ${a + b}"`. The text parts are the literal pieces and the holes are
// the values, in source order. Each hole is a child, so references and rename reach the names inside it.
public class InterpolatedStringExpression : AstNode
{
    public InterpolatedStringExpression(List<InterpolatedStringPart> parts)
    {
        Parts = parts;
        foreach (var part in parts)
        {
            if (part is InterpolatedStringHole hole)
            {
                Children.Add(hole.Value);
            }
        }
    }

    public List<InterpolatedStringPart> Parts { get; }
}
