using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC013: a module name that does not match the document's file name.
public sealed class ModuleNameAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC013", "Module name does not match the file", MessageSeverity.Warning, "Naming");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var module = context.Unit.Declarations.Children.OfType<ModuleDeclaration>().FirstOrDefault();
        if (module?.Span is not { } span)
            return;

        var fileName = Path.GetFileNameWithoutExtension(context.Unit.Document.Name);
        var declared = module.Canonicalize();

        if (declared.Split('.').Last() == fileName)
            return;

        context.Report(Descriptor, $"The module is '{declared}' but the file is '{fileName}'.", span, data: fileName);
    }
}
