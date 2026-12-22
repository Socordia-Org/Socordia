using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC030: two members of a type have the same name. A function is identified by its name and the types of its
// parameters, so overloads with different parameter types are allowed; a property or a field has no parameters and
// is identified by its name alone.
public sealed class DuplicateMemberAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC030", "Duplicate member", MessageSeverity.Error, "Structure");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var type in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<ClassDeclaration>())
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in type.Children.OfType<Declaration>())
            {
                var identity = IdentityOf(member);
                if (identity is null || member.Span is not { } span)
                    continue;

                if (seen.Add(identity))
                    continue;

                context.Report(Descriptor, $"Member '{DisplayName(member)}' is already declared in '{type.Name}'.",
                    span, data: identity, node: member);
            }
        }
    }

    // The name of a property or a function, followed by the parameter types of a function, so that overloads differ.
    private static string? IdentityOf(Declaration member) => member switch
    {
        PropertyDeclaration property => $"property:{property.Name}",
        FunctionDefinition function => $"function:{function.Signature.Name.Name}({ParameterTypes(function)})",
        _ => null,
    };

    private static string DisplayName(Declaration member) => member switch
    {
        PropertyDeclaration property => property.Name,
        FunctionDefinition function => function.Signature.Name.Name,
        _ => string.Empty,
    };

    private static string ParameterTypes(FunctionDefinition function) =>
        string.Join(",", function.Signature.Parameters.Select(parameter => parameter.Type.ToString()));
}
