namespace Socordia.CodeAnalysis.AST.Statements.Loops;

public class DoWhileStatement : AstNode
{
    public DoWhileStatement(Block body, AstNode condition)
    {
        Children.Add(body);
        Children.Add(condition);
    }

    public Block Body => (Block)Children[0];
    public AstNode Condition => Children[1];

    // The name the loop or jump is written with. Null when it has no label.
    public string? Label { get; set; }}
