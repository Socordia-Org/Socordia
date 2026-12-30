namespace Socordia.CodeAnalysis.AST.Expressions;

// Which paging clause of a query a PagingClause is: `skip` drops the first elements, `take` keeps the first ones.
// `take while` and `skip while` do the same for as long as a predicate holds.
public enum PagingKind
{
    Skip,
    Take,
    SkipWhile,
    TakeWhile
}
