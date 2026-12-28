namespace Socordia.CodeAnalysis.AST.Expressions;

// Which scalar a query ends with: `aggregate sum` adds up its elements, `aggregate count` counts them, `aggregate min` and
// `aggregate max` pick the smallest and largest, and `aggregate average` takes their mean as a f64.
public enum AggregateKind
{
    Sum,
    Count,
    Min,
    Max,
    Average
}
