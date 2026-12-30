namespace Socordia.CodeAnalysis.AST.Expressions;

// Which scalar a query ends with: `aggregate sum` adds up its elements, `aggregate count` counts them, `aggregate min` and
// `aggregate max` pick the smallest and largest, `aggregate average` takes their mean as a f64, and `aggregate first` and
// `aggregate last` take the first and the last result.
public enum AggregateKind
{
    Sum,
    Count,
    Min,
    Max,
    Average,
    First,
    Last,
    // any? predicate: true when some result satisfies the predicate, as Any(predicate) does.
    Any,
    // all? predicate: true when every result satisfies the predicate, as All(predicate) does.
    All,
    // contains value: true when the results hold the value, as Contains(value) does.
    Contains
}