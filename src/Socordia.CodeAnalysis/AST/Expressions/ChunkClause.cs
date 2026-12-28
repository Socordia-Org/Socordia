namespace Socordia.CodeAnalysis.AST.Expressions;

// `chunk size`: a query result that groups its elements into arrays of at most `size` elements. The size is its child.
public class ChunkClause : AstNode
{
    public ChunkClause(AstNode size)
    {
        Children.Add(size);
    }

    public AstNode Size => Children[0];
}
