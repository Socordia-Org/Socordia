using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC004: a function has no return type while its body returns a value. Reported only; the type cannot be guessed.
public sealed class MissingReturnTypeAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor = new("SOC004", "Missing return type", MessageSeverity.Warning);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (function.Signature.ReturnType is not null || function.Span is not { } span)
                continue;

            if (function.Body is null || !AstTraversal.DescendantsAndSelfDistinct(function.Body).OfType<ReturnStatement>().Any())
                continue;

            context.Report(Descriptor,
                $"Function '{function.Signature.Name.Name}' returns a value but has no return type.",
                function.Signature.Name.Span ?? span,
                data: function.Signature.Name.Name);
        }
    }
}
