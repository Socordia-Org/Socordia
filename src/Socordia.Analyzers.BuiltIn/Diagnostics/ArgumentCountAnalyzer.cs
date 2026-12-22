using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// SOC041: a call to a function of the document passes fewer or more arguments than the function takes. Parameters with a
// default value may be left out. Only a function declared once in the document is judged, so an overload set is skipped.
public sealed class ArgumentCountAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC041", "Wrong number of arguments", MessageSeverity.Error, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var functions = context.Unit.Declarations.Children.OfType<FunctionDefinition>()
            .Where(function => function.Parent is RootBlock)
            .GroupBy(function => function.Signature.Name.Name, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);

        foreach (var call in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<CallExpression>())
        {
            if (call.Span is not { } span || !functions.TryGetValue(call.Callee.Name, out var function))
                continue;

            var parameters = function.Signature.Parameters.ToList();
            if (parameters.Any(parameter => parameter.IsParams))
                continue;

            var required = parameters.Count(parameter => parameter.DefaultValue is null);
            var given = call.Arguments.Count();

            if (given >= required && given <= parameters.Count)
                continue;

            context.Report(Descriptor,
                $"'{call.Callee.Name}' takes {Describe(required, parameters.Count)} but {given} were given.",
                span, data: call.Callee.Name, node: call);
        }
    }

    private static string Describe(int required, int total) =>
        required == total ? $"{total} argument(s)" : $"{required} to {total} argument(s)";
}
