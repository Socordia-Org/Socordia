using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// SOC003: an import whose name is never used in the document.
public sealed class UnusedImportAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor = new("SOC003", "Unused import", MessageSeverity.Warning);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var used = UsedNames(context.Unit.Declarations);

        foreach (var import in context.Unit.Declarations.Children.OfType<ImportStatement>())
        {
            if (import.Span is not { } span)
                continue;

            var path = ModuleNames.PathOf(import.Expression);
            if (path.Length == 0)
                continue;

            // `System` and the base library modules are imported implicitly, so an explicit import of one is not
            // reported as unused.
            if (path == ModuleNames.ImplicitSystem || ModuleNames.DefaultImports.Contains(path))
                continue;

            // A wildcard import is used as soon as a name of the document comes from the namespace itself or from one
            // below it, which the provider lookup knows.
            if (import.Wildcard
                && used.Any(name => context.NamespacesOf(name).Any(ns => Covers(path, ns))))
                continue;

            // The import names a module: it is used when a name from that module appears in the document, not only
            // when the last path segment itself is spelled out.
            var lastSegment = path[(path.LastIndexOf('.') + 1)..];
            if (used.Contains(lastSegment))
                continue;

            if (context.NamesInModule(path).Any(used.Contains))
                continue;

            context.Report(Descriptor, $"'{path}' is not used.", span, data: path);
        }
    }

    // A wildcard import covers the namespace itself and the ones below it.
    private static bool Covers(string path, string @namespace) =>
        @namespace == path || @namespace.StartsWith(path + ".", StringComparison.Ordinal);

    // Names used outside import statements. The whole import expression is skipped, so a path segment is not
    // mistaken for a use of the module. Annotations are not children of their declaration, so their names are
    // collected explicitly.
    private static HashSet<string> UsedNames(AstNode root)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        Collect(root);
        return names;

        void Collect(AstNode node)
        {
            if (node is ImportStatement)
                return;

            if (node is Declaration declaration)
            {
                foreach (var annotation in declaration.Annotations)
                {
                    AddName(annotation.Name);

                    foreach (var child in annotation.Children)
                        Collect(child);
                }
            }

            if (node is SimpleTypeName simple)
                names.Add(simple.Name);
            else if (node is Identifier identifier)
                names.Add(identifier.Name);

            foreach (var child in node.Children)
                Collect(child);
        }

        void AddName(TypeName name)
        {
            var text = name.ToString();
            if (string.IsNullOrEmpty(text))
                return;

            var lastSegment = text[(text.LastIndexOf('.') + 1)..];
            if (lastSegment.Length > 0)
                names.Add(lastSegment);
        }
    }
}
