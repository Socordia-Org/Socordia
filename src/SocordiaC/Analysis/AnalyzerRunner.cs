using System.Reflection;
using Socordia.CodeAnalysis.AST;
using MrKWatkins.Ast.Position;
using Socordia.LSP.Configuration;
using Socordia.CodeAnalysis.Parsing;
using Socordia.CodeAnalysis.Validation;
using Socordia.LSP.Analysis;
using Socordia.LSP.Configuration;
using Socordia.Semantics;

namespace SocordiaC.Analysis;

// Loads the analyzers of the assemblies the project lists and runs them over each compilation unit. A finding becomes a
// build message at the level its rule sets by default. A broken analyzer is reported and skipped, so it cannot stop the
// build or hide the findings of the others.
public static class AnalyzerRunner
{
    public static IReadOnlyList<Message> Run(IEnumerable<CompilationUnit> units, IEnumerable<string> assemblyPaths,
        IEnumerable<string>? referenceAssemblies = null)
    {
        // The built-in rules run on every build, as they do in the editor; the project's own analyzers come after them.
        var analyzers = BuiltInAnalyzers().Concat(Load(assemblyPaths)).ToList();
        var severities = new DiagnosticSeverityResolver(new EditorConfigOptionsProvider(new EditorConfigReader()));
        var messages = new List<Message>();
        var allUnits = units.ToList();
        var references = (referenceAssemblies ?? []).ToList();
        // The types of the expressions come from the same snapshot the compiler binds, so a rule that needs them, such as
        // the floating-point equality check, reports at build time as it does in the editor.
        var semantic = new CompilerSemanticModel(new SemanticCompilation(allUnits, references));

        foreach (var unit in allUnits)
        {
            foreach (var analyzer in analyzers)
            {
                // The editor's options of the file reach the rules, and the names the referenced libraries declare reach
                // them as well, so a build judges a library name as the editor does.
                var context = new AnalysisContext(unit, _ => [], module => LibraryNames.In(module, references),
                    options: severities.OptionsOf(unit.Document.Name), units: allUnits,
                    knownNamespaces: () => LibraryNames.KnownNamespaces(references)) { Semantic = semantic };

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
                    // A finding covered by a SuppressMessage attribute is not reported, in the build as in the editor.
                    if (SuppressionFilter.IsSuppressed(unit.Declarations.Children.OfType<Declaration>(),
                            finding.Descriptor.Id, finding.Span))
                        continue;

                    if (ToMessage(finding, unit, severities) is { } message)
                        messages.Add(message);
                }
            }
        }

        return messages;
    }

    // A rule set to none is not reported at build time. Silent rules show only in the editor, so they are not reported either.
    private static Message? ToMessage(Finding finding, CompilationUnit unit, DiagnosticSeverityResolver severities)
    {
        var text = $"{finding.Descriptor.Id}: {finding.Message}";
        var position = PositionOf(unit, finding.Span);
        var level = severities.Resolve(finding.Descriptor, unit.Document.Name);

        var message = level switch
        {
            ConfiguredSeverity.Error => Message.Error(text, position),
            ConfiguredSeverity.Warning => Message.Warning(text, position),
            // A suggestion is reported as a warning, so it still shows in the build log with its position.
            ConfiguredSeverity.Suggestion => Message.Warning(text, position),
            _ => null
        };

        if (message is not null)
            message.Code = finding.Descriptor.Id;

        return message;
    }

    // The built-in rules, which the editor runs too. Rules that need a namespace lookup the compiler does not have are
    // left out here, so a build never reports a library type as missing an import. Exhaustiveness is enforced by the
    // compiler's own check, so the editor rule is left out to avoid reporting the same match twice. The same holds for
    // private members.
    private static IEnumerable<IDiagnosticAnalyzer> BuiltInAnalyzers() =>
        Socordia.LSP.Analysis.BuiltIn.All.Where(analyzer =>
            analyzer is not Socordia.LSP.Analysis.MissingImportAnalyzer
            and not Socordia.LSP.Analysis.ExhaustivenessAnalyzer
            and not Socordia.LSP.Analysis.PrivateMemberAccessAnalyzer);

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

    // The line and column of a span, zero-based as SafePosition expects them.
    internal static TextFilePosition PositionOf(CompilationUnit unit, (int Start, int End) span)
    {
        var text = unit.Document.Text;
        var start = Math.Clamp(span.Start, 0, text.Length);
        var line = 0;
        var lineStart = 0;

        for (var index = 0; index < start; index++)
        {
            if (text[index] == '\n')
            {
                line++;
                lineStart = index + 1;
            }
        }

        var column = start - lineStart;
        var length = Math.Max(span.End - span.Start, 1);

        return unit.Document.SafePosition(start, length, line, column);
    }
}
