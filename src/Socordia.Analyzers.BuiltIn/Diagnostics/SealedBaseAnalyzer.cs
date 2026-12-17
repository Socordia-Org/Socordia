using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC029: a class names a sealed class as its base class. The compiler reports the same error when it builds the document,
// so the editor shows it before the build.
public sealed class SealedBaseAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC029", "Base class is sealed", MessageSeverity.Error);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var type in context.Unit.Declarations.Children.OfType<ClassDeclaration>())
        {
            if (type is InterfaceDeclaration or StructDeclaration)
                continue;

            foreach (var baseName in type.Implementations)
            {
                var baseDeclaration = FindClass(context, baseName.ToString());
                if (baseDeclaration is null || !baseDeclaration.HasModifier(Modifier.Sealed))
                    continue;

                var span = ImplementMembersSupport.NameSpan(context.Unit, type) ?? type.Span;
                if (span is null)
                    continue;

                context.Report(Descriptor,
                    $"Class '{type.Name}' cannot inherit from sealed class '{baseDeclaration.Name}'",
                    span.Value, data: type.Name, node: type);
            }
        }
    }

    // The class of that name in the project, found among the parsed documents. Null when it is not a class there.
    private static ClassDeclaration? FindClass(AnalysisContext context, string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;

        var documents = context.Units ?? [context.Unit];
        return documents
            .SelectMany(unit => unit.Declarations.Children.OfType<ClassDeclaration>())
            .FirstOrDefault(declaration => declaration.Name == name);
    }
}
