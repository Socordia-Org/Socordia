using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC008: an additive operator is combined with a multiplicative one without parentheses, which reads ambiguously.
// Reported only. Binary operands carry expression spans, so the finding is reported on the combined expression.
public sealed class MixedOperatorsAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor = new("SOC008", "Mixed operators", MessageSeverity.Warning);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    private static readonly HashSet<string> Additive = ["+", "-"];
    private static readonly HashSet<string> Multiplicative = ["*", "/", "%"];

    public void Analyze(AnalysisContext context)
    {
        foreach (var binary in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<BinaryOperatorExpression>())
        {
            foreach (var operand in binary.Children.OfType<BinaryOperatorExpression>())
            {
                if (!Additive.Contains(binary.Operator) || !Multiplicative.Contains(operand.Operator))
                    continue;

                // The binary node itself now carries the span of the whole expression, so it is used directly.
                // Walking to an ancestor would report the finding on the enclosing function or statement instead.
                if (binary.Span is not { } span)
                    continue;

                context.Report(Descriptor,
                    $"Mixing '{binary.Operator}' and '{operand.Operator}' without parentheses. Add parentheses to make the order clear.",
                    span);
            }
        }
    }
}
