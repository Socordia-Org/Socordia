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
// A fix changes the current document through Changes, and may change other documents too through OtherDocuments, which
// maps a document path to its edits. A rename uses the second to update every file that refers to the renamed name.
// NewFiles creates files next to the current document (or at an absolute path) with the given content.
public sealed record CodeFix(string Title, IReadOnlyList<TextChange> Changes,
    IReadOnlyDictionary<string, IReadOnlyList<TextChange>>? OtherDocuments = null,
    IReadOnlyList<NewFile>? NewFiles = null);

public sealed record NewFile(string Path, string Content);

public sealed record TextChange(int Start, int End, string NewText);