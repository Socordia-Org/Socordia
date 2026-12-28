namespace Socordia.CodeAnalysis.AST.Expressions;

// `aggregate sum` or `aggregate count`: a query result that is a single value instead of a sequence. It has no children,
// because the elements it works on are the stream of the clauses before it.
public class AggregateClause : AstNode
{
    public AggregateClause(AggregateKind kind)
    {
        Properties.Set(nameof(Kind), kind);
    }

    public AggregateKind Kind => Properties.GetOrDefault<AggregateKind>(nameof(Kind));
}
