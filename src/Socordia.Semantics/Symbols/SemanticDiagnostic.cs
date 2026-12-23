namespace Socordia.Semantics.Symbols;

/// <summary>
/// A diagnostic produced while binding a document or resolving a symbol.
/// </summary>
/// <param name="Code">The diagnostic code.</param>
/// <param name="Message">The human-readable message.</param>
/// <param name="Severity">The severity of the diagnostic.</param>
/// <param name="Span">The source range the diagnostic refers to, when known.</param>
public sealed record SemanticDiagnostic(string Code, string Message,
    SemanticDiagnosticSeverity Severity = SemanticDiagnosticSeverity.Error, SourceSpan? Span = null)
{
    /// <summary>
    /// Formats the diagnostic as <c>Code: Message</c>.
    /// </summary>
    public override string ToString() => $"{Code}: {Message}";
}
