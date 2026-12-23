namespace Socordia.Semantics.Symbols;

/// <summary>
/// The severity of a semantic diagnostic.
/// </summary>
public enum SemanticDiagnosticSeverity
{
    /// <summary>Informational message.</summary>
    Info,

    /// <summary>Warning that does not prevent binding.</summary>
    Warning,

    /// <summary>Error that prevents binding the affected construct.</summary>
    Error
}
