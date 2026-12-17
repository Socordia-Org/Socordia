using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// A rule that inspects a compilation unit and reports diagnostics, similar to a Roslyn analyzer.
// Language users implement this interface in their own assembly and reference it from their project.
public interface IDiagnosticAnalyzer
{
    // The diagnostics this analyzer can report. Code fixes are matched to these identifiers.
    IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; }

    void Analyze(AnalysisContext context);
}
