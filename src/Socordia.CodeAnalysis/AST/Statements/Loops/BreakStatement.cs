namespace Socordia.CodeAnalysis.AST.Statements.Loops;

public class BreakStatement : AstNode
{
    // The name the loop or jump is written with. Null when it has no label.
    public string? Label { get; set; }}
