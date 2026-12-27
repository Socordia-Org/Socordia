using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC044: `==` or `!=` compares two floating-point values exactly. A rounding error makes the result depend on the order
// of the arithmetic, so the comparison should use `~==` with an `Approx` tolerance. The rule needs the semantic model to
// know the operand types, and stays silent without it.
public sealed class RawFloatEqualityAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC044", "Exact comparison of floating-point values", MessageSeverity.Warning, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        if (context.Semantic is not { } semantic)
            return;

        foreach (var binary in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations)
                     .OfType<BinaryOperatorExpression>())
        {
            if (binary.Operator is not ("==" or "!=") || binary.Span is not { } span)
                continue;

            if (!IsFloating(semantic, context.Unit, binary.Left) && !IsFloating(semantic, context.Unit, binary.Right))
                continue;

            context.Report(Descriptor,
                $"'{binary.Operator}' compares floating-point values exactly. Use '~==' with an Approx tolerance.",
                span, data: binary.Operator);
        }
    }

    private static bool IsFloating(ISemanticModel semantic, CompilationUnit unit, AstNode node) =>
        semantic.TypeDisplayOf(unit, node) is "f64" or "f32";
}
