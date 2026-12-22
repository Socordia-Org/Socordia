using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC026: a property that no document of the project reads or writes. It needs the semantic model, since the accesses
// can be in other documents, so it is silent when the host does not provide one. Public properties and properties with
// an underscore prefix are left alone, because a library or a framework may use them from outside the project.
public sealed class UnusedPropertyAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC026", "Unused property", MessageSeverity.Info, "Usage", ConfiguredSeverity.Suggestion);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        if (context.Semantic is not { } semantic)
            return;

        foreach (var property in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<PropertyDeclaration>())
        {
            var name = property.Name;
            if (property.Span is not { } span || name.StartsWith('_') || property.HasModifier(Modifier.Public))
                continue;

            if (semantic.FindUsages(name).Any())
                continue;

            context.Report(Descriptor, $"Property '{name}' is never used in the project.", span, data: name,
                node: property);
        }
    }
}
