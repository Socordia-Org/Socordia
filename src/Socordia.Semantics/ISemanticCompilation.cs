using Socordia.CodeAnalysis.AST;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics;

/// <summary>
/// A snapshot of the open documents and the libraries they reference. The compiler binds a compilation, the language
/// server binds the buffers of the workspace; both ask the same models the same questions.
/// </summary>
public interface ISemanticCompilation
{
    /// <summary>
    /// Gets the parsed compilation units that make up the snapshot.
    /// </summary>
    IReadOnlyList<CompilationUnit> Units { get; }

    /// <summary>
    /// Gets the paths of the referenced assemblies.
    /// </summary>
    IReadOnlyList<string> Assemblies { get; }

    /// <summary>
    /// Gets the identifiers of all documents in the snapshot.
    /// </summary>
    IReadOnlyList<DocumentId> Documents { get; }

    /// <summary>
    /// Gets the semantic model for a document at position zero.
    /// </summary>
    /// <param name="document">The document to bind.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    SemanticModel GetModel(DocumentId document, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the semantic model for a document at a specific cursor offset with the enclosing declarations.
    /// </summary>
    /// <param name="document">The document to bind.</param>
    /// <param name="matchings">The declarations the cursor position sits in, innermost first.</param>
    /// <param name="offset">The offset of the cursor in the document.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    SemanticModel GetModel(DocumentId document, IReadOnlyList<AstNode> matchings, int offset,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the semantic model for a compilation unit at an optional cursor offset and with optional enclosing
    /// declarations.
    /// </summary>
    /// <param name="unit">The unit to bind.</param>
    /// <param name="matchings">The declarations the cursor position sits in, innermost first.</param>
    /// <param name="offset">The offset of the cursor in the unit.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    SemanticModel GetModel(CompilationUnit unit, IReadOnlyList<AstNode>? matchings = null, int offset = 0,
        CancellationToken cancellationToken = default);
}
