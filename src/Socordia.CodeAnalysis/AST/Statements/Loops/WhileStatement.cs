namespace Socordia.CodeAnalysis.AST.Statements.Loops;

public class WhileStatement : AstNode
{
    public WhileStatement(AstNode condition, Block body)
    {
        Children.Add(condition);
        Children.Add(body);
    }

    public AstNode Condition => Children.First;
    public Block Body => (Block)Children.Last;

    // The name the loop or jump is written with. Null when it has no label.
    public string? Label { get; set; }}
