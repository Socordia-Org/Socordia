using System.Xml;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// SOC029: the `param` entries of a doc comment no longer match the parameters of the function, for example after a
// parameter was renamed.
public sealed class DocCommentMismatchAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC029", "Doc comment does not match the function", MessageSeverity.Warning);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var function in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<FunctionDefinition>())
        {
            var root = function.DocCommentOrDefault?.Document.DocumentElement;
            if (root is null || function.Span is not { } span)
                continue;

            var parameters = function.Signature.Parameters.ToList();
            var names = parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);

            // A `param` that names no parameter of the function is left over from a rename or a removal.
            foreach (var param in ParamElements(root))
            {
                var name = param.GetAttribute("name");
                if (name.Length > 0 && !names.Contains(name))
                {
                    context.Report(Descriptor,
                        $"Doc comment documents parameter '{name}', which '{function.Signature.Name.Name}' does not have.",
                        span, data: name, node: function);
                }
            }

            // A parameter the doc comment does not describe is reported once, so the comment can be completed.
            var documented = ParamElements(root).Select(param => param.GetAttribute("name")).ToHashSet(StringComparer.Ordinal);
            foreach (var parameter in parameters.Where(parameter => !documented.Contains(parameter.Name)))
            {
                context.Report(Descriptor,
                    $"Parameter '{parameter.Name}' of '{function.Signature.Name.Name}' is missing from its doc comment.",
                    parameter.Span ?? span, data: parameter.Name, node: function);
            }
        }
    }

    // The `param` elements of the comment, at its top level.
    private static IEnumerable<XmlElement> ParamElements(XmlElement root) =>
        root.SelectNodes("param")!.OfType<XmlElement>();
}
