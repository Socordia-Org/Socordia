using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC037: a `let` binding is assigned again. Only `let mut` may change its value after the declaration.
public sealed class ImmutableAssignmentAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC037", "Assignment to an immutable binding", MessageSeverity.Error, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (function.Body is null)
                continue;

            var locals = AstTraversal.DescendantsAndSelfDistinct(function.Body).OfType<VariableStatement>().ToList();
            var immutable = ImmutableLocals(function);
            if (immutable.Count == 0)
                continue;

            foreach (var assignment in AstTraversal.DescendantsAndSelfDistinct(function.Body).OfType<BinaryOperatorExpression>())
            {
                if (assignment.Operator != "=" || assignment.Left is not Identifier target || target.Span is not { } span)
                    continue;

                if (!immutable.Contains(target.Name))
                    continue;

                // An assignment before the `let` is not to that binding: the name is not declared there yet.
                var declaration = locals.First(local => local.Name == target.Name);
                if (declaration.Span is not { } declared || span.Start < declared.End)
                    continue;

                context.Report(Descriptor, $"'{target.Name}' is immutable; declare it with 'let mut' to assign it.",
                    span, data: target.Name, node: target);
            }
        }
    }

    // The `let` bindings of the function that are not `mut`, by name. A name declared twice is left out, because the
    // assignment could mean either declaration.
    private static HashSet<string> ImmutableLocals(FunctionDefinition function)
    {
        var declared = AstTraversal.DescendantsAndSelfDistinct(function.Body!).OfType<VariableStatement>()
            .GroupBy(variable => variable.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .Select(group => group.Single())
            .Where(variable => !variable.IsMutable)
            .Select(variable => variable.Name);

        return new HashSet<string>(declared, StringComparer.Ordinal);
    }
}
