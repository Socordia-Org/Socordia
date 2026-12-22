using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC027: the condition of an `if` or `while` is the literal `true` or `false`, so the test never changes and one branch
// is dead. The rule only looks at a literal; it does not evaluate constant expressions.
public sealed class ConstantConditionAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC027", "Constant condition", MessageSeverity.Warning, "Usage", ConfiguredSeverity.Warning);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var node in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations))
        {
            var condition = node switch
            {
                IfStatement statement => statement.Condition,
                WhileStatement loop => loop.Condition,
                _ => null
            };

            if (condition is not LiteralNode { Value: bool value } || node.Span is not { } span)
                continue;

            var keyword = node is IfStatement ? "if" : "while";
            context.Report(Descriptor,
                $"The condition of this '{keyword}' is always {(value ? "true" : "false")}.",
                span, data: value ? "true" : "false", node: node);
        }
    }
}
