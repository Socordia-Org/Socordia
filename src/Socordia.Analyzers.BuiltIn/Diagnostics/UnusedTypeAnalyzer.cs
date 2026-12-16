using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC025: a type that no document of the project uses. It needs the semantic model, since the uses of a type can be in
// other documents, so it is silent when the host does not provide one. Public types and types with annotations are
// left alone, because a library or a framework may use them from outside the project.
public sealed class UnusedTypeAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC025", "Unused type", MessageSeverity.Info, "Usage", ConfiguredSeverity.Suggestion);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        if (context.Semantic is not { } semantic)
            return;

        foreach (var type in context.Unit.Declarations.Children.OfType<ClassDeclaration>())
        {
            var name = type.Name;
            if (type.Span is not { } span || name.StartsWith('_') || type.HasModifier(Modifier.Public)
                || type.Annotations.Count > 0)
            {
                continue;
            }

            if (semantic.FindUsages(name).Any())
                continue;

            context.Report(Descriptor, $"Type '{name}' is never used in the project.", span, data: name, node: type);
        }
    }
}
