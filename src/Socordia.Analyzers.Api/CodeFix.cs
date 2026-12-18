namespace Socordia.LSP.Analysis;

// A titled set of edits. Each edit replaces the span from Start to End with NewText, in document offsets.
// A fix changes the current document through Changes, and may change other documents too through OtherDocuments, which
// maps a document path to its edits. A rename uses the second to update every file that refers to the renamed name.
// NewFiles creates files next to the current document (or at an absolute path) with the given content.
// RenameTo renames the current file to the given name in its folder, without its extension.
public sealed record CodeFix(string Title, IReadOnlyList<TextChange> Changes,
    IReadOnlyDictionary<string, IReadOnlyList<TextChange>>? OtherDocuments = null,
    IReadOnlyList<NewFile>? NewFiles = null,
    string? RenameTo = null);
