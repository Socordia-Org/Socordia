namespace Socordia.CodeAnalysis.AST.Expressions;

// `aggregate sum` or `aggregate count`: a query result that is a single value instead of a sequence. It has no children,
// because the elements it works on are the stream of the clauses before it. `any?`, `all?` and `contains?` have a child: the
// predicate or the value, which is evaluated on the elements of the stream.
public class AggregateClause : AstNode
{
    public AggregateClause(AggregateKind kind, AstNode? predicate = null)
    {
        Properties.Set(nameof(Kind), kind);
        if (predicate is not null)
        {
            Children.Add(predicate);
        }
    }

    public AggregateKind Kind => Properties.GetOrDefault<AggregateKind>(nameof(Kind));

    // The predicate of `any?` and `all?`, or the value of `contains?`. Null for the aggregates that take none.
    public AstNode? Predicate => Children.Count > 0 ? Children[0] : null;
}