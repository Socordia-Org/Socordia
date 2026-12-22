using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Operators;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC033: an `operator func` must be named after an operator the language can overload, such as `add` or `less_than`.
// Any other name has no runtime operator to map to, so the function would never be used as one.
public sealed class UnknownOperatorNameAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC033", "Unknown operator name", MessageSeverity.Error, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (!function.HasModifier(Modifier.Operator) || function.Span is not { } span)
                continue;

            var name = function.Signature.Name.Name;

            if (OperatorNames.IsOperatorName(name))
                continue;

            context.Report(Descriptor,
                $"'{name}' is not an operator name; use one such as 'add', 'sub' or 'less_than'.",
                span, data: name, node: function);
        }
    }
}
