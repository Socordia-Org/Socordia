using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC032: a lambda created in a loop reads a variable declared outside the loop body, such as the loop variable of a
// `for` or a `let` before the loop. Every iteration shares that one binding, so the closure sees the last value rather
// than the value of its own iteration. Declare a fresh variable inside the body to capture the current value.
public sealed class LoopClosureCaptureAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC032", "Closure captures a loop variable", MessageSeverity.Warning, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (function.Body is null)
                continue;

            foreach (var loop in AstTraversal.DescendantsAndSelfDistinct(function.Body))
            {
                AnalyzeLoop(context, function, loop);
            }
        }
    }

    private static void AnalyzeLoop(AnalysisContext context, FunctionDefinition function, AstNode loop)
    {
        var loopVariable = loop is ForStatement { VarExpr: Identifier id } ? id.Name : null;
        var body = loop switch
        {
            ForStatement statement => (AstNode)statement.Body,
            WhileStatement statement => statement.Body,
            _ => null
        };

        if (body is null)
            return;

        // A name declared inside the body is new on every iteration, so it is not shared.
        var declaredInBody = AstTraversal.DescendantsAndSelfDistinct(body).OfType<VariableStatement>().Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
        var declaredBeforeLoop = AstTraversal.DescendantsAndSelfDistinct(function.Body!).OfType<VariableStatement>().Select(v => v.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var lambda in AstTraversal.DescendantsAndSelfDistinct(body).OfType<LambdaExpression>())
        {
            if (lambda.Span is not { } span)
                continue;

            var parameters = lambda.Parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);
            var captured = AstTraversal.DescendantsAndSelfDistinct(lambda.Body).OfType<Identifier>()
                .Select(identifier => identifier.Name)
                .FirstOrDefault(name => !parameters.Contains(name) && !declaredInBody.Contains(name)
                    && (name == loopVariable || declaredBeforeLoop.Contains(name)));

            if (captured is null)
                continue;

            context.Report(Descriptor,
                $"This lambda captures '{captured}' from outside the loop, so every iteration shares one value.",
                span, data: captured, node: lambda);
        }
    }
}
