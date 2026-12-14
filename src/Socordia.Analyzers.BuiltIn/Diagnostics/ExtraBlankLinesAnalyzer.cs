using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC017: more than one empty line in a row. The threshold is fixed at one; the rule is off by default, so a project opts
// in through its .editorconfig.
public sealed class ExtraBlankLinesAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC017", "Extra blank lines", MessageSeverity.Info, "Style", ConfiguredSeverity.None);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var text = context.Unit.Document.Text;
        var offset = 0;
        var blankRun = 0;
        var extraStart = -1;

        foreach (var line in text.Split('\n'))
        {
            var lineStart = offset;
            offset += line.Length + 1;

            if (line.TrimEnd('\r').Trim().Length > 0)
            {
                if (blankRun > 1)
                    Report(context, extraStart, lineStart);

                blankRun = 0;
                extraStart = -1;
                continue;
            }

            blankRun++;
            if (blankRun == 2)
                extraStart = lineStart;
        }
    }

    private static void Report(AnalysisContext context, int start, int end)
    {
        context.Report(Descriptor, "More than one empty line in a row.", (start, end));
    }
}