namespace Socordia.Semantics.Symbols;

public sealed record SymbolInfo(Symbol? Symbol, IReadOnlyList<Symbol> Candidates, BindingResult Result)
{
    public static SymbolInfo None => new(null, [], BindingResult.Error);
}
