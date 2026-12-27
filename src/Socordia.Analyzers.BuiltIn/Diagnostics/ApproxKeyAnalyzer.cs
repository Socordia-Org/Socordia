using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC045: an `Approx<T>` used as the key of a dictionary or a set. A tolerance comparison is not an equivalence: two
// values can each be within the tolerance of a third and still differ from one another, so a hash lookup finds
// different keys for values that compare equal. The rule reports the type written as the key of `Dictionary` and
// `HashSet`. It cannot see a comparer passed at construction, so that case is not reported.
public sealed class ApproxKeyAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC045", "Approx used as a dictionary or set key", MessageSeverity.Warning, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var generic in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations)
                     .OfType<GenericTypeName>())
        {
            if (generic.Span is not { } span || !IsKeyed(generic) || generic.GenericArguments.Count == 0)
                continue;

            if (generic.GenericArguments[0] is not GenericTypeName key || key.Name != "Approx" || key.Span is not { } keySpan)
                continue;

            context.Report(Descriptor,
                $"'Approx' is a tolerance comparison, not an equivalence, so '{generic.Name}' can lose entries that compare equal.",
                keySpan);
        }
    }

    private static bool IsKeyed(GenericTypeName generic) =>
        generic.Name is "Dictionary" or "HashSet";
}
