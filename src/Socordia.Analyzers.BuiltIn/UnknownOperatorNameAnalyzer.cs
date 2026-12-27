using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Operators;
using Socordia.CodeAnalysis.Parsing;
using System.Text.RegularExpressions;

namespace Socordia.LSP.Analysis;

// SOC033: an `operator func` must be named after an operator the language can overload, such as `add` or `less_than`.
// Any other name has no runtime operator to map to, so the function would never be used as one.
public sealed class UnknownOperatorNameAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC033", "Unknown operator name", MessageSeverity.Error, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            if (!function.HasModifier(Modifier.Operator) || function.Span is not { } span)
                continue;

            var name = function.Signature.Name.Name;

            if (OperatorNames.IsOperatorName(name))
                continue;

            context.Report(Descriptor,
                $"'{name}' is not an operator name; use one such as 'add', 'sub' or 'less_than'.",
                NameSpan(context.Unit.Document.Text, span, name), data: name, node: function);
        }
    }

    // The span of the name itself. A declaration's span covers the whole function, so the name is searched for inside
    // it; the first whole-word match is the declared name, since it comes before the parameters and the body.
    private static (int Start, int End) NameSpan(string text, (int Start, int End) declaration, string name)
    {
        var match = Regex.Match(text[declaration.Start..declaration.End], $@"\b{Regex.Escape(name)}\b");
        return match.Success
            ? (declaration.Start + match.Index, declaration.Start + match.Index + match.Length)
            : declaration;
    }
}
