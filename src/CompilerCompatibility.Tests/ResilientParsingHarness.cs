using Xunit;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Macros;
using Socordia.CodeAnalysis.Mixins;
using Socordia.CodeAnalysis.Parsing;

namespace CompilerCompatibility.Tests;

// Parses and expands a source the way a tool does, on a small stack and with a time limit, so a hang fails the test.
internal static class ResilientParsingHarness
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public static List<string> Run(string source, IReadOnlyList<string>? librarySources = null)
    {
        List<string>? messages = null;
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                messages = ParseAndExpand(source, librarySources ?? []);
            }
            catch (Exception e)
            {
                failure = e;
            }
        }, maxStackSize: 1024 * 1024) { IsBackground = true };

        thread.Start();

        Assert.True(thread.Join(Limit), $"The input did not finish in time:\n{source}");
        Assert.True(failure is null, $"An exception escaped: {failure}\nInput:\n{source}");

        return messages!;
    }

    private static List<string> ParseAndExpand(string source, IReadOnlyList<string> librarySources)
    {
        var unit = CompilationUnit.FromText("input.scs", source);
        List<CompilationUnit> libraries = [.. librarySources.Select(library => CompilationUnit.FromText("library.scs", library))];

        var macros = new MacroExpander(unit.Messages, isDebug: true);
        macros.Collect(unit.Declarations, document: unit.Document);

        var mixins = new MixinExpander(unit.Messages);
        mixins.Collect(unit);

        foreach (var library in libraries)
        {
            mixins.Collect(library);
            macros.Collect(library.Declarations, fromReference: true, document: library.Document);
        }

        mixins.Expand(unit, keepDeclarations: true);
        macros.Expand(unit.Declarations, unit.Document);

        return [.. unit.Messages.Select(message => message.Text)];
    }
}
