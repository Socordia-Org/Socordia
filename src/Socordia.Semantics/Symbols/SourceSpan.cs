namespace Socordia.Semantics.Symbols;

/// <summary>
/// A range of text in one document of the semantic snapshot.
/// </summary>
/// <param name="Document">The name of the document.</param>
/// <param name="Start">The zero-based start offset of the range.</param>
/// <param name="End">The zero-based end offset of the range.</param>
public sealed record SourceSpan(string Document, int Start, int End);
