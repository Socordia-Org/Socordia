using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;

namespace Socordia.CodeAnalysis.Parsing;

// The clauses of one query, read in the order they are written after its source. A query and a continuation read them the
// same way, so the parser fills this once and both build their query from it.
public class QueryClauses
{
    public List<LetClause> Lets { get; init; } = [];
    public List<JoinClause> Joins { get; init; } = [];
    public List<NestedFromClause> NestedFroms { get; init; } = [];
    public List<AstNode> Predicates { get; init; } = [];
    public AstNode? DistinctKey { get; init; }
    public List<OrderingClause> Orderings { get; init; } = [];
    public List<PagingClause> Paging { get; init; } = [];
    public bool Reverse { get; init; }
    public AstNode Result { get; init; } = null!;
}
