namespace Socordia.LSP.Analysis;

// Offers a repair for one or more diagnostics, similar to a Roslyn code fix provider.
public interface ICodeFixProvider
{
    // The diagnostic identifiers this provider can repair, for example "SOC001".
    IReadOnlyList<string> FixableDiagnosticIds { get; }

    // Returns the fixes for a finding. Each fix describes the edits to apply to the document.
    IEnumerable<CodeFix> Fix(Finding finding, string documentText);
}
