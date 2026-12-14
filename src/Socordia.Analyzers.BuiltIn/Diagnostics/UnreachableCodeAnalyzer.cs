using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC006: statements that follow a return in the same block can never run.
public sealed class UnreachableCodeAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor = new("SOC006", "Unreachable code", MessageSeverity.Warning);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var block in RuleSupport.Descendants(context.Unit.Declarations).OfType<Block>())
        {
            var statements = block.Children.ToList();
            var returnIndex = statements.FindIndex(s => s is ReturnStatement);
            if (returnIndex < 0 || returnIndex == statements.Count - 1)
                continue;

            var after = statements[returnIndex + 1];
            if (after.Span is { } span)
                context.Report(Descriptor, "This code can never run because it follows a return.", span);
        }
    }
}
