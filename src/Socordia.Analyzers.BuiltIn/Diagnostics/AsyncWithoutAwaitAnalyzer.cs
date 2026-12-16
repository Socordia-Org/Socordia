using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC024: an async function that never awaits runs synchronously and needlessly wraps its result, so either remove
// `async` or await a task. Abstract and extern declarations have no body and are left to the compiler's async check.
public sealed class AsyncWithoutAwaitAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC024", "Async function without await", MessageSeverity.Warning, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in RuleSupport.Descendants(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (!function.HasModifier(Modifier.Async) || function.Body is null || function.Span is not { } span)
                continue;

            if (RuleSupport.Descendants(function.Body).OfType<AwaitExpression>().Any())
                continue;

            var name = function.Signature.Name.Name;
            context.Report(Descriptor,
                $"Async function '{name}' does not await; remove 'async' or await a task.",
                span, data: name, node: function);
        }
    }
}
