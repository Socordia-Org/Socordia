namespace Socordia.LSP.Analysis;

// Offers a repair for one or more diagnostics, similar to a Roslyn code fix provider.
public interface ICodeFixProvider
{
    // The diagnostic identifiers this provider can repair, for example "SOC001".
    IReadOnlyList<string> FixableDiagnosticIds { get; }

    // Returns the fixes for a finding. Each fix describes the edits to apply to the document.
    IEnumerable<CodeFix> Fix(Finding finding, string documentText);
}

// A titled set of edits. Each edit replaces the span from Start to End with NewText, in document offsets.
public sealed record CodeFix(string Title, IReadOnlyList<TextChange> Changes);

public sealed record TextChange(int Start, int End, string NewText);