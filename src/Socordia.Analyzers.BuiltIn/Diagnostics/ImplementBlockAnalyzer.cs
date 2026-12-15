using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

// SOC023: an implement block stands in the same file as the declaration of its type. A class gets its own file for the
// definition and the implementation lives next to it in `<dateiname>.implementation.scs`.
public sealed class ImplementBlockAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC023", "Implement block in the same file as its type", MessageSeverity.Warning, "Structure");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var definitions = TypeNamesInFile(context.Unit);

        foreach (var implementation in context.Unit.Declarations.Children.OfType<ImplementationDeclaration>())
        {
            var target = TargetName(implementation.Target);
            if (target.Length == 0 || !definitions.Contains(target))
                continue;

            var span = implementation.Span ?? implementation.Target.Span;
            if (span is null)
                continue;

            var newFile = FileNameWithoutExtension(context.Unit.Document.Name) + ".implementation.scs";

            context.Report(Descriptor,
                $"The implement block for '{target}' is in the same file as its definition; move it to '{newFile}'.",
                span.Value, data: newFile, node: implementation);
        }
    }

    private static HashSet<string> TypeNamesInFile(CompilationUnit unit)
    {
        HashSet<string> names = new(StringComparer.Ordinal);

        foreach (var declaration in unit.Declarations.Children.OfType<Declaration>())
        {
            // StructDeclaration and InterfaceDeclaration derive from ClassDeclaration.
            if (declaration is not (ClassDeclaration or EnumDeclaration or UnionDeclaration or UnitDeclaration))
                continue;

            if (DeclarationNames.Of(declaration) is { Length: > 0 } name)
                names.Add(name);
        }

        return names;
    }

    // The type name an implement target refers to, without a namespace prefix or generic arguments.
    private static string TargetName(TypeName target)
    {
        var text = target.ToString() ?? string.Empty;

        var angle = text.IndexOf('<');
        if (angle >= 0)
            text = text[..angle];

        var dot = text.LastIndexOf('.');
        if (dot >= 0)
            text = text[(dot + 1)..];

        return text.Trim();
    }

    private static string FileNameWithoutExtension(string path)
    {
        var separator = path.LastIndexOfAny(['\\', '/']);
        var name = separator >= 0 ? path[(separator + 1)..] : path;

        var dot = name.LastIndexOf('.');
        var stem = dot > 0 ? name[..dot] : name;

        return stem.Length == 0 ? "document" : stem;
    }
}
