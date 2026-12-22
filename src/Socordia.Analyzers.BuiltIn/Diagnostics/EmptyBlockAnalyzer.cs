using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC010: an `if` body with no statements. Fix: remove the empty `if`, since it does nothing.
public sealed class EmptyBlockAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC010", "Empty block", MessageSeverity.Warning, "Style");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var statement in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<IfStatement>())
        {
            if (statement.Span is not { } span || statement.Body.Children.Count > 0)
                continue;

            context.Report(Descriptor, "This 'if' has an empty body.", span, node: statement);
        }
    }
}
