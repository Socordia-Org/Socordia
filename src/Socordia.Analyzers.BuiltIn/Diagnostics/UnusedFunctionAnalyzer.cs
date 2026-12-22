using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC015: a function that is never called in the document and is not a public member. It is reported as a hint, since a
// function called from another document or a library cannot be seen from here.
public sealed class UnusedFunctionAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC015", "Unused function", MessageSeverity.Info, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var calls = AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<CallExpression>()
            .Select(call => call.Callee.Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            var name = function.Signature.Name.Name;
            if (function.Span is not { } span || name == "main" || name.StartsWith('_') || calls.Contains(name))
                continue;

            if (function.HasModifier(Modifier.Public))
                continue;

            context.Report(Descriptor, $"Function '{name}' is never called in this document.", span, data: name);
        }
    }
}
