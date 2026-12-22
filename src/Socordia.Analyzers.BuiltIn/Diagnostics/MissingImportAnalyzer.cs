using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// Reports a type name that is used but neither declared in the document nor imported, while a known namespace provides it.
public sealed class MissingImportAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC001", "Type is not imported", MessageSeverity.Error);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var declared = DeclaredNames(context.Unit.Declarations);

        // A wildcard import covers the namespaces below its path, so the namespace that provides the type may not be
        // spelled out itself.
        var imports = context.Unit.Declarations.Children.OfType<ImportStatement>()
            .Select(import => (Path: ModuleNames.PathOf(import.Expression), import.Wildcard))
            .Where(import => import.Path.Length > 0)
            .Concat(ModuleNames.DefaultImports.Select(module => (Path: module, Wildcard: false)))
            .Append((ModuleNames.ImplicitSystem, false))
            .ToList();

        foreach (var typeName in UsedSimpleTypeNames(context.Unit.Declarations))
        {
            if (declared.Contains(typeName.Name))
                continue;

            // The name is already reachable through an import, so there is nothing to report.
            var providers = context.NamespacesOf(typeName.Name).ToList();
            if (providers.Count == 0 || providers.Any(provider => imports.Any(import => Covers(import, provider))))
                continue;

            // Type names carry no span of their own, so the span of the statement that uses them is searched for the name.
            if (SpanOf(context, typeName) is not { } span)
                continue;

            context.Report(Descriptor,
                $"'{typeName.Name}' is not imported. Add 'import {providers[0]}'.",
                span,
                data: providers[0]);
        }
    }

    // A wildcard import covers the namespace itself and the ones below it, a plain one only its own.
    private static bool Covers((string Path, bool Wildcard) import, string @namespace) =>
        import.Wildcard
            ? @namespace == import.Path || @namespace.StartsWith(import.Path + ".", StringComparison.Ordinal)
            : @namespace == import.Path;

    // The span of the nearest ancestor that has one, narrowed to the occurrence of the name inside that text.
    private static (int Start, int End)? SpanOf(AnalysisContext context, AstNode node)
    {
        // The root block has no parent, and asking for it throws, so the walk stops at the last node with one.
        for (var current = node.HasParent ? node.Parent : null; current is not null;
             current = current.HasParent ? current.Parent : null)
        {
            if (current.Span is not { } outer)
                continue;

            var text = context.Unit.Document.Text;
            var index = text.IndexOf(((SimpleTypeName)node).Name, outer.Start, outer.End - outer.Start, StringComparison.Ordinal);
            return index < 0 ? outer : (index, index + ((SimpleTypeName)node).Name.Length);
        }

        return null;
    }

    private static bool IsQualifiedGeneric(SimpleTypeName name) =>
        name is GenericTypeName generic && generic.Namespace.Length > 0;

    // Names declared at the top level of the document, which are visible without an import.
    private static HashSet<string> DeclaredNames(RootBlock root)
    {
        return root.Children.OfType<Declaration>()
            .Select(DeclarationNames.Of)
            .OfType<string>()
            .ToHashSet();
    }

    // Simple type names that are not part of a qualified name, so the name must be found through an import. A generic
    // name written with its namespace, such as `System.Collections.Generic.IList<T>`, is qualified too.
    private static IEnumerable<SimpleTypeName> UsedSimpleTypeNames(AstNode node)
    {
        if (node is SimpleTypeName simple && node.Parent is not QualifiedTypeName && !IsQualifiedGeneric(simple))
            yield return simple;

        foreach (var child in node.Children)
        foreach (var found in UsedSimpleTypeNames(child))
            yield return found;
    }
}
