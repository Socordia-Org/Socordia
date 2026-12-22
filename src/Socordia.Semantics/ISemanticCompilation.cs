using Socordia.CodeAnalysis.AST;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics;

// A snapshot of the open documents and the libraries they reference. The compiler binds a compilation, the language
// server binds the buffers of the workspace; both ask the same models the same questions.
public interface ISemanticCompilation
{
    IReadOnlyList<CompilationUnit> Units { get; }
    IReadOnlyList<string> Assemblies { get; }
    IReadOnlyList<DocumentId> Documents { get; }

    SemanticModel GetModel(DocumentId document);
    SemanticModel GetModel(DocumentId document, IReadOnlyList<AstNode> matchings, int offset);
    SemanticModel GetModel(CompilationUnit unit, IReadOnlyList<AstNode>? matchings = null, int offset = 0);
}
