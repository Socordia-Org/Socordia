using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC048: a constructor that only stores its parameters in fields of the same name, `Name = name;` for each one. A
// primary constructor, `class Name(name: string)`, says the same without the constructor body. The finding carries the
// class in its payload, so the quick fix can rewrite the class header.
public sealed class PrimaryConstructorAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC048", "Constructor can be a primary constructor", MessageSeverity.Info, "Style",
            ConfiguredSeverity.Suggestion);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var type in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<ClassDeclaration>())
        {
            if (type is StructDeclaration || type.PrimaryParameters.Count > 0)
                continue;

            foreach (var constructor in type.Children.OfType<ConstructorDefinition>())
            {
                if (constructor.Span is not { } span || !StoresOnlyParameters(constructor))
                    continue;

                context.Report(Descriptor,
                    $"The constructor of '{type.Name}' only stores its parameters and can be a primary constructor.",
                    span, data: type.Name, node: constructor, payload: type);
            }
        }
    }

    // True when the body is one `field = parameter;` per parameter, with the same name on both sides and no other
    // statement. Such a body is exactly what a primary constructor generates.
    private static bool StoresOnlyParameters(ConstructorDefinition constructor)
    {
        if (constructor.Body is not { } body || constructor.IsExpressionBody)
            return false;

        var parameters = constructor.Signature.Parameters.ToList();
        var statements = body.Children.ToList();
        if (parameters.Count == 0 || statements.Count != parameters.Count)
            return false;

        for (var index = 0; index < parameters.Count; index++)
        {
            if (statements[index] is not BinaryOperatorExpression { Operator: "=" } assignment
                || assignment.Children[0] is not Identifier field || assignment.Children[1] is not Identifier value
                || field.Name != parameters[index].Name || value.Name != parameters[index].Name)
            {
                return false;
            }
        }

        return true;
    }
}

// Rewrites a constructor that only stores its parameters into a primary constructor: the parameters move into the class
// header, and the constructor is removed. A `mut` parameter keeps its writable property.
public sealed class PrimaryConstructorFix : ICodeFixProvider
{
    public IReadOnlyList<string> FixableDiagnosticIds { get; } = [PrimaryConstructorAnalyzer.Descriptor.Id];

    public IEnumerable<CodeFix> Fix(Finding finding, string documentText)
    {
        if (finding.Node is not ConstructorDefinition constructor || finding.Payload is not ClassDeclaration type
            || constructor.Span is not { } constructorSpan || type.Span is not { } typeSpan)
        {
            yield break;
        }

        // The parameters are copied as written, so their types and `mut` keep their text.
        var parameters = constructor.Signature.Parameters.ToList();
        if (parameters.Any(parameter => parameter.Span is not { } span || span.End > documentText.Length))
        {
            yield break;
        }

        var texts = parameters.Select(parameter => documentText.Substring(parameter.Span!.Value.Start,
            parameter.Span.Value.End - parameter.Span.Value.Start));

        var (_, nameEnd) = ClassNameSpan(documentText, typeSpan, type.Name);
        var header = "(" + string.Join(", ", texts) + ")";

        yield return new CodeFix($"Use a primary constructor for '{type.Name}'",
            [new TextChange(nameEnd, nameEnd, header), new TextChange(constructorSpan.Start, constructorSpan.End, string.Empty)]);
    }

    // The span of the class name in the header of the class, so the parameters are written right after it.
    private static (int Start, int End) ClassNameSpan(string text, (int Start, int End) span, string name)
    {
        var index = text.IndexOf(name, span.Start, StringComparison.Ordinal);
        return index >= 0 && index + name.Length <= span.End ? (index, index + name.Length) : (span.Start, span.Start);
    }
}
