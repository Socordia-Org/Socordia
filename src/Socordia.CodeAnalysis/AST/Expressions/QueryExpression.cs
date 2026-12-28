using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Expressions;

// `from name [: type] in source [let name = value]* [where predicate]* select result`. The compiler finds the `Where` and
// `Select` methods of the source itself, so any type that offers them can be queried, as in C#.
public class QueryExpression : AstNode
{
    public QueryExpression(string variable, TypeName? variableType, AstNode source, List<LetClause> lets,
        List<AstNode> predicates, AstNode result, List<OrderingClause>? orderings = null, List<JoinClause>? joins = null,
        AstNode? distinctKey = null, List<PagingClause>? paging = null, string? indexVariable = null,
        List<NestedFromClause>? nestedFroms = null, bool reverse = false)
    {
        Properties.Set(nameof(Variable), variable);
        Properties.Set(nameof(VariableType), variableType);
        Properties.Set(nameof(IndexVariable), indexVariable);
        Properties.Set(nameof(LetCount), lets.Count);
        Properties.Set(nameof(JoinCount), joins?.Count ?? 0);
        Properties.Set(nameof(NestedFromCount), nestedFroms?.Count ?? 0);
        Properties.Set(nameof(OrderingCount), orderings?.Count ?? 0);
        Properties.Set(nameof(PagingCount), paging?.Count ?? 0);
        Properties.Set(nameof(PredicateCount), predicates.Count);
        Properties.Set(nameof(HasDistinct), distinctKey is not null);
        Properties.Set(nameof(Reverse), reverse);

        // An incomplete query has no source or no result yet, so only the parts that were parsed are kept as children.
        // The positions of the children stay fixed, so a missing source or result is left as a placeholder node.
        Children.Add(source ?? new EmptyNode());
        Children.Add(result ?? new EmptyNode());
        foreach (var let in lets)
        {
            Children.Add(let);
        }

        foreach (var join in joins ?? [])
        {
            Children.Add(join);
        }

        foreach (var nested in nestedFroms ?? [])
        {
            Children.Add(nested);
        }

        foreach (var predicate in predicates)
        {
            Children.Add(predicate);
        }

        if (distinctKey is not null)
        {
            Children.Add(distinctKey);
        }

        foreach (var ordering in orderings ?? [])
        {
            Children.Add(ordering);
        }

        foreach (var page in paging ?? [])
        {
            Children.Add(page);
        }
    }

    public string Variable => Properties.GetOrThrow<string>(nameof(Variable));

    // The type written after the variable, or null when the type comes from the source.
    public TypeName? VariableType => Properties.GetOrDefault<TypeName?>(nameof(VariableType));

    // The name bound to the zero-based position of each element, from `from item at index in source`, or null.
    public string? IndexVariable => Properties.GetOrDefault<string?>(nameof(IndexVariable));

    private int LetCount => Properties.GetOrDefault<int>(nameof(LetCount));

    private int JoinCount => Properties.GetOrDefault<int>(nameof(JoinCount));

    private int NestedFromCount => Properties.GetOrDefault<int>(nameof(NestedFromCount));

    private int OrderingCount => Properties.GetOrDefault<int>(nameof(OrderingCount));

    private int PagingCount => Properties.GetOrDefault<int>(nameof(PagingCount));

    private int PredicateCount => Properties.GetOrDefault<int>(nameof(PredicateCount));

    private bool HasDistinct => Properties.GetOrDefault<bool>(nameof(HasDistinct));

    // The children after the source and the result, in the order the clauses are lowered: lets, joins, nested froms, the
    // predicates, the distinct key, the orderings, then the paging clauses.
    private int JoinStart => 2 + LetCount;
    private int NestedFromStart => JoinStart + JoinCount;
    private int PredicateStart => NestedFromStart + NestedFromCount;
    private int DistinctIndex => PredicateStart + PredicateCount;
    private int OrderingStart => DistinctIndex + (HasDistinct ? 1 : 0);
    private int PagingStart => OrderingStart + OrderingCount;

    public AstNode Source => Children[0];
    public AstNode Result => Children[1];

    // The `let` clauses in order. Each one can read the variables of the clauses before it.
    public IEnumerable<LetClause> Lets => Children.Skip(2).Take(LetCount).Cast<LetClause>();

    // The `join` clauses in order, after the lets. Each one can read the variables of the clauses before it.
    public IEnumerable<JoinClause> Joins => Children.Skip(JoinStart).Take(JoinCount).Cast<JoinClause>();

    // The nested `from` clauses in order. Each one pairs the stream so far with the elements of its source.
    public IEnumerable<NestedFromClause> NestedFroms =>
        Children.Skip(NestedFromStart).Take(NestedFromCount).Cast<NestedFromClause>();

    // The `where` predicates in the order written. Each one filters the results of the predicates before it.
    public IEnumerable<AstNode> Predicates => Children.Skip(PredicateStart).Take(PredicateCount);

    // The key of `distinct by`. Each element is kept once per key, the first one in input order.
    public AstNode? DistinctKey => HasDistinct ? Children[DistinctIndex] : null;

    // The `orderby` keys in order. Each key sorts the results of the keys before it.
    public IEnumerable<OrderingClause> Orderings =>
        Children.Skip(OrderingStart).Take(OrderingCount).Cast<OrderingClause>();

    // The `skip` and `take` clauses in the order they are written, after the sorting.
    public IEnumerable<PagingClause> Paging => Children.Skip(PagingStart).Take(PagingCount).Cast<PagingClause>();

    // `reverse` turns the results around after the paging. It is a flag, so it adds no child and no position shifts.
    public bool Reverse => Properties.GetOrDefault<bool>(nameof(Reverse));
}

// A `let name = value` clause of a query. Its name and value are its children, so it has a span of its own.
public class LetClause : AstNode
{
    public LetClause(Identifier name, AstNode value)
    {
        Children.Add(name);
        Children.Add(value);
    }

    public Identifier Name => (Identifier)Children[0];
    public AstNode Value => Children[1];
}
