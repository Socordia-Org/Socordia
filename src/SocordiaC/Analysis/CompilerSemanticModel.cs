using Socordia.CodeAnalysis.AST;
using Socordia.LSP.Analysis;
using Socordia.Semantics;

namespace SocordiaC.Analysis;

// The semantic model the build hands to the analyzers: the types of the expressions of one document, from the same
// snapshot the compiler binds. Usages are found by resolving each identifier of the name through the binder.
public sealed class CompilerSemanticModel(SemanticCompilation compilation) : ISemanticModel
{
    public IEnumerable<(string Document, (int Start, int End) Span)> FindDeclarations(string name) => [];

    /// <summary>
    /// Every identifier of the given name in the project that resolves to a declaration of that name, so a use is
    /// reported where it is written and not at the declaration.
    /// </summary>
    public IEnumerable<(string Document, (int Start, int End) Span)> FindUsages(string name)
    {
        foreach (var unit in compilation.Units)
        {
            var model = compilation.GetModel(unit);

            foreach (var identifier in AstTraversal.DescendantsAndSelfDistinct(unit.Declarations).OfType<Identifier>())
            {
                if (identifier.Name != name || identifier.Span is not { } span)
                    continue;

                var symbol = model.GetSymbolInfo(identifier).Symbol;
                if (symbol is null || symbol.Name != name || symbol.Declaration is null)
                    continue;

                // The declaration itself is not a use of it.
                if (symbol.Declaration.Span == span)
                    continue;

                yield return (unit.Document.Name, span);
            }
        }
    }

    public string? TypeDisplayOf(CompilationUnit unit, AstNode node) =>
        compilation.GetModel(unit).GetTypeInfo(node).Display;
}
