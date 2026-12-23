using Socordia.CodeAnalysis.AST;

namespace Socordia.Semantics.Symbols;

/// <summary>
/// A document of the snapshot, named the way the compiler names it: by its file path or its inline name.
/// </summary>
/// <param name="Name">The document name.</param>
public sealed record DocumentId(string Name)
{
    /// <summary>
    /// Creates the identifier for a compilation unit.
    /// </summary>
    /// <param name="unit">The compilation unit whose document is identified.</param>
    public static DocumentId Of(CompilationUnit unit) => new(unit.Document.Name);

    /// <summary>
    /// Returns the document name.
    /// </summary>
    public override string ToString() => Name;
}
