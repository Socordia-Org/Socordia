using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC028: an `await` inside a function that is not `async`. The compiler rejects this as well; the editor reports it from the
// syntax alone, without resolving types, so it shows before a build. Nested functions count on their own: an `await` in a
// lambda or inner function belongs to the nearest enclosing function.
public sealed class AwaitOutsideAsyncAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC028", "Await outside an async function", MessageSeverity.Error, "Usage", ConfiguredSeverity.Error);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (function.HasModifier(Modifier.Async) || function.Body is null)
                continue;

            // One finding per function: its first await marks the span, and the fix adds `async` to the function once.
            if (OwnAwaits(function.Body).FirstOrDefault() is not { Span: { } span })
                continue;

            context.Report(Descriptor, "'await' can only be used inside an async function.", span, node: function);
        }
    }

    // The await expressions of a body that belong to it, not to a function nested inside it.
    private static IEnumerable<AwaitExpression> OwnAwaits(AstNode body)
    {
        var pending = new Stack<AstNode>();
        pending.Push(body);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (current is AwaitExpression await)
                yield return await;

            if (current is FunctionDefinition && current != body)
                continue;

            foreach (var child in current.Children)
            {
                if (child is not null)
                    pending.Push(child);
            }
        }
    }
}
