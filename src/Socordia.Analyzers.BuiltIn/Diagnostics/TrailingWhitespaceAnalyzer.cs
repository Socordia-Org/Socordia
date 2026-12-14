using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC018: a line ends with spaces or tabs. The formatter removes them when it runs, so this rule is off by default in
// favour of the editor's own cleanup.
public sealed class TrailingWhitespaceAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC018", "Trailing whitespace", MessageSeverity.Info, "Style", ConfiguredSeverity.Suggestion);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var text = context.Unit.Document.Text;
        var offset = 0;

        foreach (var line in text.Split('\n'))
        {
            var content = line.TrimEnd('\r');
            var trimmed = content.TrimEnd(' ', '\t');
            if (trimmed.Length < content.Length)
            {
                var start = offset + trimmed.Length;
                context.Report(Descriptor, "The line ends with whitespace.", (start, offset + content.Length));
            }

            offset += line.Length + 1;
        }
    }
}