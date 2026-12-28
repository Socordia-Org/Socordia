namespace Socordia.CodeAnalysis.AST.Expressions;

// Which paging clause of a query a PagingClause is: `skip` drops the first elements, `take` keeps the first ones.
public enum PagingKind
{
    Skip,
    Take
}
