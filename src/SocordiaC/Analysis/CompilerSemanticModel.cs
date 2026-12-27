using Socordia.CodeAnalysis.AST;
using Socordia.LSP.Analysis;
using Socordia.Semantics;

namespace SocordiaC.Analysis;

// The semantic model the build hands to the analyzers: the types of the expressions of one document, from the same
// snapshot the compiler binds. A name lookup is not offered at build time, so the project-wide queries answer nothing.
public sealed class CompilerSemanticModel(SemanticCompilation compilation) : ISemanticModel
{
    public IEnumerable<(string Document, (int Start, int End) Span)> FindDeclarations(string name) => [];

    public IEnumerable<(string Document, (int Start, int End) Span)> FindUsages(string name) => [];

    public string? TypeDisplayOf(CompilationUnit unit, AstNode node) =>
        compilation.GetModel(unit).GetTypeInfo(node).Display;
}
