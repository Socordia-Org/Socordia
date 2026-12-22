using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC011: a local variable has the same name as a variable of an enclosing function, so the outer one is hidden.
public sealed class ShadowedLocalAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC011", "Shadowed local", MessageSeverity.Warning, "Style");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (function.Body is null)
                continue;

            var parameters = function.Signature.Parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);

            foreach (var variable in function.Body.Children.OfType<VariableStatement>())
            {
                if (variable.Span is not { } span || !parameters.Contains(variable.Name))
                    continue;

                context.Report(Descriptor, $"'{variable.Name}' hides the parameter of the same name.", span, data: variable.Name);
            }
        }
    }
}
