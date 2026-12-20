namespace Socordia.CodeAnalysis.AST.Statements;

public class CatchStatement : AstNode
{
    public CatchStatement(Identifier exceptionType, Identifier exceptionValueName, Block body, AstNode? filter = null)
    {
        Children.Add(exceptionType);
        Children.Add(exceptionValueName);
        Children.Add(body);
        if (filter is not null)
        {
            Children.Add(filter);
        }
    }

    public Identifier ExceptionType => (Identifier)Children[0];
    public Identifier ExceptionValueName => (Identifier)Children[1];
    public Block Body => (Block)Children[2];
    public AstNode? Filter => Children.Count > 3 ? Children[3] : null;
}