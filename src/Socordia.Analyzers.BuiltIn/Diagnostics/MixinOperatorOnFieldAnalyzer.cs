using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC034: a mixin that applies an operator such as `<` to `$field` only works for field types that have that operator.
// The mixin does not know the field types, so the check is a warning on the mixin, not an error in generated code.
public sealed class MixinOperatorOnFieldAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC034", "Operator on a mixin field", MessageSeverity.Warning, "Usage");

    private static readonly HashSet<string> Operators = ["<", ">", "<=", ">=", "+", "-", "*", "/"];

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var mixin in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<MixinDeclaration>())
        {
            foreach (var expression in AstTraversal.DescendantsAndSelfDistinct(mixin).OfType<BinaryOperatorExpression>())
            {
                if (!Operators.Contains(expression.Operator) || expression.Span is not { } span)
                    continue;

                // The placeholder `$field` is the field of the type that includes the mixin, so it stands in the source
                // text of the operands. The check reads the text of both operands, which the expression carries.
                if (!(IsFieldPlaceholder(expression.Left) || IsFieldPlaceholder(expression.Right)))
                    continue;

                context.Report(Descriptor,
                    $"Mixin '{mixin.Name}' applies '{expression.Operator}' to a field, which only works for field types "
                    + "that have that operator. Call 'CompareTo' or a method the field type provides instead.",
                    span, data: mixin.Name, node: expression);
            }
        }
    }

    private static bool IsFieldPlaceholder(AstNode? node) =>
        node is Placeholder { Name.Name: "field" };
}
