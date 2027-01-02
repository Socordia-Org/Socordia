using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// SOC004: an import names a namespace that is not declared by the project or referenced assemblies.
public sealed class UnknownNamespaceAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC004", "Unknown namespace", MessageSeverity.Error);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var import in context.Unit.Declarations.Children.OfType<ImportStatement>())
        {
            if (import.Span is not { } importSpan)
                continue;

            var path = ModuleNames.PathOf(import.Expression);
            if (path.Length == 0)
                continue;

            var text = context.Unit.Document.Text.ToString();
            var start = Math.Clamp(import.Span.Value.Start, 0, text.Length);
            var end = Math.Clamp(import.Span.Value.End, 0, text.Length);
            if (end <= start)
                continue;

            var importText = text[start..end];
            if (!importText.Contains(';'))
                continue;

            var known = context.KnownNamespaces
                .Concat(context.Units.Select(ModuleNames.Of).OfType<string>())
                .Concat(ModuleNames.DefaultImports)
                .Concat([ModuleNames.ImplicitSystem])
                .ToHashSet(StringComparer.Ordinal);

            if (Resolves(path, known))
                continue;

            var expressionSpan = import.Expression.Span;
            var span = expressionSpan is { } found
                ? found
                : (importSpan.Start, importSpan.End);

            context.Report(Descriptor,
                $"Namespace '{path}' does not exist.",
                span,
                data: path);
        }
    }

    private static bool Resolves(string path, IReadOnlySet<string> known) =>
        known.Contains(path)
        || known.Any(namespaceName =>
            namespaceName.StartsWith(path + ".", StringComparison.Ordinal));
}
