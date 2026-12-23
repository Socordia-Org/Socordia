namespace Socordia.Semantics.Symbols;

/// <summary>
/// The result of resolving a call or callable reference to one overload.
/// </summary>
/// <param name="Selected">The chosen candidate, or <see langword="null"/> when no candidate applies.</param>
/// <param name="Candidates">All candidates considered for the call.</param>
/// <param name="Arguments">How each argument maps onto the selected candidate's parameters.</param>
/// <param name="Result">Whether overload resolution succeeded, was incomplete, or failed.</param>
/// <param name="Diagnostics">The diagnostics produced while resolving the call.</param>
public sealed record OverloadResult(Symbol? Selected, IReadOnlyList<Symbol> Candidates,
    IReadOnlyList<ArgumentMapping> Arguments, BindingResult Result, IReadOnlyList<SemanticDiagnostic> Diagnostics)
{
    /// <summary>
    /// Creates an empty failed result, optionally carrying one diagnostic.
    /// </summary>
    /// <param name="diagnostic">The diagnostic to include, when one is known.</param>
    public static OverloadResult None(SemanticDiagnostic? diagnostic = null) =>
        new(null, [], [], BindingResult.Error, diagnostic is null ? [] : [diagnostic]);

    /// <summary>
    /// The parameters of the selected candidate, or an empty list when none was selected.
    /// </summary>
    public IReadOnlyList<ParameterSymbol> Parameters => Selected?.Parameters ?? [];
}
