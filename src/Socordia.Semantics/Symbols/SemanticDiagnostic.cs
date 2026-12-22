namespace Socordia.Semantics.Symbols;

public sealed record SemanticDiagnostic(string Code, string Message,
    SemanticDiagnosticSeverity Severity = SemanticDiagnosticSeverity.Error, SourceSpan? Span = null)
{
    public override string ToString() => $"{Code}: {Message}";
}
