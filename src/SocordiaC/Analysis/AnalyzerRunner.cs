using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Analysis;
using Socordia.LSP.Configuration;

namespace SocordiaC.Analysis;

// Loads the analyzers of the assemblies the project lists and runs them over each compilation unit. A finding becomes a
// build message at the level its rule sets by default. A broken analyzer is reported and skipped, so it cannot stop the
// build or hide the findings of the others.
public static class AnalyzerRunner
{
    public static IReadOnlyList<Message> Run(IEnumerable<CompilationUnit> units, IEnumerable<string> assemblyPaths)
    {
        var analyzers = Load(assemblyPaths);
        var messages = new List<Message>();

        foreach (var unit in units)
        {
            foreach (var analyzer in analyzers)
            {
                var context = new AnalysisContext(unit, _ => []);

                try
                {
                    analyzer.Analyze(context);
                }
                catch (Exception ex)
                {
                    messages.Add(Message.Warning($"Analyzer {analyzer.GetType().FullName} failed: {ex.Message}"));
                    continue;
                }

                foreach (var finding in context.Findings)
                {
                    if (ToMessage(finding, unit) is { } message)
                        messages.Add(message);
                }
            }
        }

        return messages;
    }

    // A rule set to none is not reported at build time. Silent rules show only in the editor, so they are not reported either.
    private static Message? ToMessage(Finding finding, CompilationUnit unit)
    {
        var text = $"{finding.Descriptor.Id}: {finding.Message} ({unit.Document.Name}, {finding.Span.Start}..{finding.Span.End})";
        var level = finding.Descriptor.DefaultLevel ?? (finding.Descriptor.Severity == MessageSeverity.Error
            ? ConfiguredSeverity.Error
            : finding.Descriptor.Severity == MessageSeverity.Warning ? ConfiguredSeverity.Warning : ConfiguredSeverity.Suggestion);

        return level switch
        {
            ConfiguredSeverity.Error => Message.Error(text),
            ConfiguredSeverity.Warning => Message.Warning(text),
            // There is no position-less info message; a suggestion is reported as a warning, so it still shows in the build log.
            ConfiguredSeverity.Suggestion => Message.Warning(text),
            _ => null
        };
    }

    private static List<IDiagnosticAnalyzer> Load(IEnumerable<string> assemblyPaths)
    {
        var analyzers = new List<IDiagnosticAnalyzer>();

        foreach (var path in assemblyPaths)
        {
            Assembly assembly;
            try
            {
                assembly = Assembly.LoadFrom(Path.GetFullPath(path));
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var type in assembly.GetTypes())
            {
                if (type.IsAbstract || type.IsInterface || !typeof(IDiagnosticAnalyzer).IsAssignableFrom(type))
                    continue;

                if (Activator.CreateInstance(type) is IDiagnosticAnalyzer analyzer)
                    analyzers.Add(analyzer);
            }
        }

        return analyzers;
    }
}