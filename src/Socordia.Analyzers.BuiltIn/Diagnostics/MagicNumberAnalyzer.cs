using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC012: a numeric literal other than 0 and 1 inside an expression. Such a number is clearer as a named constant.
public sealed class MagicNumberAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC012", "Magic number", MessageSeverity.Info, "Style");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var literal in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<LiteralNode>())
        {
            if (literal.Span is not { } span || !IsMagic(literal.Value))
                continue;

            context.Report(Descriptor, $"The number {literal.Value} has no name.", span, data: literal.Value.ToString());
        }
    }

    private static bool IsMagic(object value) => value switch
    {
        int number => number is not (0 or 1),
        long number => number is not (0 or 1),
        double number => number is not (0 or 1),
        _ => false
    };
}
