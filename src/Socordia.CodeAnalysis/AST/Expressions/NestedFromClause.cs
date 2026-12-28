namespace Socordia.CodeAnalysis.AST.Expressions;

// `from name in source` after the first `from` of a query: each element of the stream is paired with every element of the
// source, as SelectMany does in C#. The variable and the source are its children.
public class NestedFromClause : AstNode
{
    public NestedFromClause(Identifier variable, AstNode source)
    {
        Children.Add(variable);
        Children.Add(source);
    }

    public Identifier Variable => (Identifier)Children[0];
    public AstNode Source => Children[1];
}
