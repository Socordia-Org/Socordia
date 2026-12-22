namespace Socordia.Semantics.Symbols;

public sealed record OverloadResult(Symbol? Selected, IReadOnlyList<Symbol> Candidates,
    IReadOnlyList<ArgumentMapping> Arguments, BindingResult Result, IReadOnlyList<SemanticDiagnostic> Diagnostics)
{
    public static OverloadResult None(SemanticDiagnostic? diagnostic = null) =>
        new(null, [], [], BindingResult.Error, diagnostic is null ? [] : [diagnostic]);

    public IReadOnlyList<ParameterSymbol> Parameters => Selected?.Parameters ?? [];
}
