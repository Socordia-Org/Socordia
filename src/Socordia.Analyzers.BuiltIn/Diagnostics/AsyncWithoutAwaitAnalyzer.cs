using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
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
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (!function.HasModifier(Modifier.Async) || function.Body is null || function.Span is not { } span)
                continue;

            // `await for` consumes an asynchronous sequence, so it counts as an await just like `await expr`.
            // An async iterator yields its values instead of returning a task, so it does not need an await.
            var awaits = AstTraversal.DescendantsAndSelfDistinct(function.Body).Any(node =>
                node is AwaitExpression || node is ForStatement { IsAwait: true } || node is YieldStatement);
            if (awaits)
                continue;

            var name = function.Signature.Name.Name;
            context.Report(Descriptor,
                $"Async function '{name}' does not await; remove 'async' or await a task.",
                span, data: name, node: function);
        }
    }
}
