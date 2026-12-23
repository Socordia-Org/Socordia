namespace Socordia.Semantics.Symbols;

/// <summary>
/// The result of resolving a symbol at a source position.
/// </summary>
/// <param name="Symbol">The chosen symbol, or <see langword="null"/> when nothing resolved.</param>
/// <param name="Candidates">All symbols that could be meant, for overload lists and completion.</param>
/// <param name="Result">Whether the resolution succeeded, was incomplete, or failed.</param>
public sealed record SymbolInfo(Symbol? Symbol, IReadOnlyList<Symbol> Candidates, BindingResult Result)
{
    /// <summary>
    /// An empty result with no matching symbol and a failed binding result.
    /// </summary>
    public static SymbolInfo None => new(null, [], BindingResult.Error);
}
