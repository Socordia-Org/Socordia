using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC009: a parameter is declared but never used in the body of its function. Fix: prefix the name with `_`, which marks
// it as intentionally unused.
public sealed class UnusedParameterAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC009", "Unused parameter", MessageSeverity.Warning, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (function.Body is null)
                continue;

            var reads = AstTraversal.DescendantsAndSelfDistinct(function.Body).OfType<Identifier>()
                .Select(identifier => identifier.Name)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var parameter in function.Signature.Parameters)
            {
                if (parameter.Span is not { } span || parameter.Name.StartsWith('_') || reads.Contains(parameter.Name))
                    continue;

                context.Report(Descriptor, $"Parameter '{parameter.Name}' is never used.", span, data: parameter.Name);
            }
        }
    }
}
