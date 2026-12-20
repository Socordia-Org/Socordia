namespace Socordia.CodeAnalysis.AST.Statements;

// `yield return value;` suspends the iterator and produces a value. `yield break;` ends the sequence; it has no value.
public class YieldStatement : AstNode
{
    public YieldStatement(AstNode value, bool isBreak = false)
    {
        Children.Add(value);
        IsBreak = isBreak;
    }

    public AstNode Value => Children.First;

    public bool IsBreak { get; }
}
