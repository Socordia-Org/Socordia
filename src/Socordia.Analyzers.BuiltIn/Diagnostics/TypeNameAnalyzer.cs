using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC013: a file whose top-level types do not include one named after the file. The module is not checked.
public sealed class TypeNameAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC013", "Type name does not match the file", MessageSeverity.Warning, "Naming");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var fileName = Path.GetFileNameWithoutExtension(context.Unit.Document.Name);

        var types = context.Unit.Declarations.Children
            .Select(declaration => (Declaration: declaration, Name: TypeNameOf(declaration)))
            .Where(item => item.Name is not null)
            .ToList();

        // A file without a top-level type, such as a file of tag declarations, has no type to match.
        if (types.Count == 0 || types.Any(item => item.Name == fileName))
            return;

        var first = types[0];
        if (first.Declaration.Span is not { } span)
            return;

        // The type's name is passed as the data, so the fix can rename the file to it.
        context.Report(Descriptor, $"The type is '{first.Name}' but the file is '{fileName}'.", span, data: first.Name);
    }

    // The name of a type declaration, or null for anything that is not a type.
    private static string? TypeNameOf(AstNode declaration) => declaration switch
    {
        ClassDeclaration type => type.Name,
        EnumDeclaration @enum => @enum.Name,
        UnionDeclaration union => union.Name,
        BitFieldDeclaration bitField => bitField.Name,
        UnitDeclaration unit => unit.Name,
        UnitGroupDeclaration group => group.Name,
        MixinDeclaration mixin => mixin.Name,
        _ => null
    };
}
