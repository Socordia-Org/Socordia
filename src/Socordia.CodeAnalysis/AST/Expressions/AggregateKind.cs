namespace Socordia.CodeAnalysis.AST.Expressions;

// Which scalar a query ends with: `aggregate sum` adds up its elements, `aggregate count` counts them.
public enum AggregateKind
{
    Sum,
    Count
}
