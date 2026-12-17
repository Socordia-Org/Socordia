namespace Socordia.CodeAnalysis.AST.Statements;

// `raise Changed(value);`: raises an event of the enclosing type. The expression is the call of the event, whose
// handlers are the ones subscribed to it.
public class RaiseStatement : AstNode
{
    public RaiseStatement(AstNode expression)
    {
        Children.Add(expression);
    }

    public AstNode Expression => Children.First;
}
