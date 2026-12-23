using Socordia.CodeAnalysis.AST;

namespace Socordia.LSP.Analysis;

// Symbol information an analyzer can ask for beyond the syntax tree of one document: where a name is declared and
// where it is used across the project. Optional, so an analyzer that needs it checks for null first.
public interface ISemanticModel
{
    // The declarations of a name across the project's documents, as (document, span).
    IEnumerable<(string Document, (int Start, int End) Span)> FindDeclarations(string name);

    // The uses of a name across the project's documents, excluding its declarations, as (document, span).
    IEnumerable<(string Document, (int Start, int End) Span)> FindUsages(string name);

    // The type of a node as the host resolves it, or null when the host cannot resolve it.
    string? TypeDisplayOf(CompilationUnit unit, AstNode node) => null;
}
