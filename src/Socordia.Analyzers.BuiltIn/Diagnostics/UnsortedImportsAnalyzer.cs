using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.LSP.Analysis;

// SOC016: a run of neighbouring import lines is not in alphabetical order. The run is reported once, from its first import
// to the end of its last one, and the formatter's sort-imports rule orders it the same way.
public sealed class UnsortedImportsAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC016", "Imports are not sorted", MessageSeverity.Info, "Style", ConfiguredSeverity.Suggestion);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var text = context.Unit.Document.Text;
        var imports = context.Unit.Declarations.Children.OfType<ImportStatement>()
            .Where(import => import.Span is not null)
            .OrderBy(import => import.Span!.Value.Start)
            .ToList();

        var runStart = 0;
        for (var index = 1; index <= imports.Count; index++)
        {
            if (index < imports.Count && IsNeighbour(text, imports[index - 1], imports[index]))
                continue;

            if (index - runStart >= 2 && !InOrder(text, imports, runStart, index))
            {
                var first = imports[runStart].Span!.Value.Start;
                var last = imports[index - 1].Span!.Value.End;
                context.Report(Descriptor, "The imports are not sorted alphabetically.", (first, last));
            }

            runStart = index;
        }
    }

    // Two imports belong to the same run when only whitespace or semicolons lie between them.
    private static bool IsNeighbour(string text, ImportStatement before, ImportStatement after)
    {
        var gap = text[before.Span!.Value.End..after.Span!.Value.Start];
        return gap.All(c => char.IsWhiteSpace(c) || c == ';');
    }

    private static bool InOrder(string text, List<ImportStatement> imports, int from, int to)
    {
        for (var i = from + 1; i < to; i++)
        {
            var previous = ImportText(text, imports[i - 1]);
            var current = ImportText(text, imports[i]);
            if (string.Compare(previous, current, StringComparison.OrdinalIgnoreCase) > 0)
                return false;
        }

        return true;
    }

    private static string ImportText(string text, ImportStatement import) =>
        text[import.Span!.Value.Start..import.Span!.Value.End].Trim().TrimEnd(';');
}