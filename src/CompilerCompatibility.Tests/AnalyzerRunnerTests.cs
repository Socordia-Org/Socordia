using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Analysis;
using Socordia.LSP.Configuration;
using SocordiaC.Analysis;
using Xunit;

namespace CompilerCompatibility.Tests;

// The analyzers a project lists run over its units, and their findings reach the build as messages.
public class AnalyzerRunnerTests
{
    // A property declared twice, and a function declared twice with the same parameter types, are reported by SOC030.
    // Overloads that differ in their parameter types are not duplicates.
    [Fact]
    public void DuplicateMember_ReportsRepeatedPropertyAndSameSignatureFunction_NotOverloads()
    {
        var unit = Parse(
            "class Box {\n" +
            "    prop Size: i32 { get { return 1; } }\n" +
            "    prop Size: i32 { get { return 2; } }\n" +
            "    func Add(a: i32) -> i32 { return a; }\n" +
            "    func Add(a: i32) -> i32 { return a + 1; }\n" +
            "    func Add(a: string) -> string { return a; }\n" +
            "}\n");

        // The built-in rules run on their own, so the assembly is not listed: listing it would run them twice.
        var messages = AnalyzerRunner.Run([unit], []);
        var duplicates = messages.Where(m => m.Text.StartsWith("SOC030", StringComparison.Ordinal)).ToList();

        Assert.Equal(2, duplicates.Count);
        Assert.Contains(duplicates, m => m.Text.Contains("'Size'", StringComparison.Ordinal));
        Assert.Contains(duplicates, m => m.Text.Contains("'Add'", StringComparison.Ordinal));
    }

    // A constructor that only stores its parameters is reported by SOC048; one that does more is not.
    [Fact]
    public void PrimaryConstructor_ReportsOnlyAConstructorThatStoresItsParameters()
    {
        var stores = Parse(
            "class Point {\n" +
            "    let X: i32;\n" +
            "    let Y: i32;\n" +
            "    constructor(X: i32, Y: i32) {\n" +
            "        X = X;\n" +
            "        Y = Y;\n" +
            "    }\n" +
            "}\n");

        var doesMore = Parse(
            "class Point {\n" +
            "    let X: i32;\n" +
            "    constructor(X: i32) {\n" +
            "        X = X + 1;\n" +
            "    }\n" +
            "}\n");

        var storeMessages = AnalyzerRunner.Run([stores], []);
        Assert.Contains(storeMessages, m => m.Text.StartsWith("SOC048", StringComparison.Ordinal));

        var moreMessages = AnalyzerRunner.Run([doesMore], []);
        Assert.DoesNotContain(moreMessages, m => m.Text.StartsWith("SOC048", StringComparison.Ordinal));
    }

    // The quick fix moves the parameters of a storing constructor into the class header and removes the constructor.
    [Fact]
    public void PrimaryConstructorFix_MovesTheParametersIntoTheHeader()
    {
        const string text = "class Point {\n" +
                            "    let X: i32;\n" +
                            "    constructor(X: i32) {\n" +
                            "        X = X;\n" +
                            "    }\n" +
                            "}\n";
        var unit = Parse(text);
        var type = unit.Declarations.Children.OfType<Socordia.CodeAnalysis.AST.Declarations.ClassDeclaration>().Single();
        var constructor = type.Children.OfType<Socordia.CodeAnalysis.AST.Declarations.ConstructorDefinition>().Single();

        var finding = new Socordia.LSP.Analysis.Finding(Socordia.LSP.Analysis.PrimaryConstructorAnalyzer.Descriptor,
            "msg", constructor.Span!.Value, type.Name, constructor, type);

        var fix = Assert.Single(new Socordia.LSP.Analysis.PrimaryConstructorFix().Fix(finding, text));

        var result = ApplyEdits(text, fix.Changes);
        Assert.Contains("class Point(X: i32) {", result, StringComparison.Ordinal);
        Assert.DoesNotContain("constructor", result, StringComparison.Ordinal);
    }

    private static string ApplyEdits(string text, IEnumerable<Socordia.LSP.Analysis.TextChange> changes)
    {
        // Applied from the end, so the offsets of the earlier edits stay valid.
        foreach (var change in changes.OrderByDescending(change => change.Start))
            text = text.Remove(change.Start, change.End - change.Start).Insert(change.Start, change.NewText);
        return text;
    }

    // A doc comment whose param names a parameter the function no longer has, and a parameter it does not describe,
    // are both reported by SOC029.
    [Fact]
    public void DocCommentMismatch_ReportsStaleAndMissingParams()
    {
        var unit = Parse(
            "/// <summary>Adds.</summary>\n" +
            "/// <param name=\"left\">The first value.</param>\n" +
            "/// <param name=\"gone\">Removed.</param>\n" +
            "func Add(left: i32, right: i32) -> i32 {\n" +
            "    return left + right;\n" +
            "}\n");

        var messages = AnalyzerRunner.Run([unit], [typeof(Socordia.LSP.Analysis.DocCommentMismatchAnalyzer).Assembly.Location]);

        Assert.Contains(messages, m => m.Text.StartsWith("SOC029", StringComparison.Ordinal)
            && m.Text.Contains("'gone'", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Text.StartsWith("SOC029", StringComparison.Ordinal)
            && m.Text.Contains("'right'", StringComparison.Ordinal));
    }

    // A use of an @Experimental function is reported by SOC047 at the use, with the message the attribute gives.
    [Fact]
    public void ExperimentalUse_ReportsSOC047WithTheAttributeMessage()
    {
        var unit = Parse(
            "@Experimental(\"The signature may change\")\n" +
            "func parse() -> i32 { return 1; }\n" +
            "func main() { let x = parse(); }\n");

        var messages = AnalyzerRunner.Run([unit], []);
        var message = Assert.Single(messages, m => m.Text.StartsWith("SOC047", StringComparison.Ordinal));
        Assert.Contains("The signature may change", message.Text, StringComparison.Ordinal);
    }

    private static CompilationUnit Parse(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"analyzer_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);

        return CompilationUnit.FromFile(path);
    }

    // A rule with the Warning default reports every declaration whose name is `Bad`.
    private sealed class RejectBadNames : IDiagnosticAnalyzer
    {
        public static readonly DiagnosticDescriptor Descriptor =
            new("TST001", "Bad name", MessageSeverity.Warning);

        public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

        public void Analyze(AnalysisContext context)
        {
            context.Report(Descriptor, "The name Bad is not allowed.", (0, 1));
        }
    }

    // A rule set to none by default is not reported at build time.
    private sealed class SilentRule : IDiagnosticAnalyzer
    {
        public static readonly DiagnosticDescriptor Descriptor =
            new("TST002", "Off by default", MessageSeverity.Warning, DefaultLevel: ConfiguredSeverity.None);

        public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

        public void Analyze(AnalysisContext context)
        {
            context.Report(Descriptor, "Hidden.", (0, 1));
        }
    }

    [Fact]
    public void Analyzer_IsRunOnEveryUnit_AndItsFindingBecomesAWarning()
    {
        // The analyzer type is found by reflection in the test assembly, so the runner sees it as it would see a project DLL.
        var assembly = typeof(RejectBadNames).Assembly.Location;
        var unit = Parse("let X: i32;");

        var messages = AnalyzerRunner.Run([unit], [assembly]);

        var message = Assert.Single(messages, m => m.Text.StartsWith("TST001", StringComparison.Ordinal));
        Assert.Equal(MessageSeverity.Warning, message.Severity);
    }

    [Fact]
    public void RuleSetToNone_IsNotReportedAtBuildTime()
    {
        var assembly = typeof(SilentRule).Assembly.Location;

        var messages = AnalyzerRunner.Run([Parse("let X: i32;")], [assembly]);

        Assert.DoesNotContain(messages, m => m.Text.StartsWith("TST002", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingAssembly_IsSkippedWithoutFailing()
    {
        var messages = AnalyzerRunner.Run([Parse("let X: i32;")], [Path.Combine(Path.GetTempPath(), "does-not-exist.dll")]);

        Assert.Empty(messages);
    }

    [Fact]
    public void AsyncFunctionWithoutAwait_ReportsBuiltInSOC024Warning()
    {
        var unit = Parse("async func Work() -> System.Threading.Tasks.Task {\n    return;\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        var message = Assert.Single(messages, m => m.Text.StartsWith("SOC024", StringComparison.Ordinal));
        Assert.Equal(MessageSeverity.Warning, message.Severity);
        Assert.Contains("does not await", message.Text);
    }

    [Fact]
    public void AsyncFunctionWithOnlyAwaitFor_DoesNotReportSOC024()
    {
        var unit = Parse("async func Work(stream: System.Collections.Generic.IAsyncEnumerable<i32>) -> System.Threading.Tasks.Task {\n"
                         + "    await for x in stream {\n        let y = x;\n    }\n    return;\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.DoesNotContain(messages, m => m.Text.StartsWith("SOC024", StringComparison.Ordinal));
    }

    [Fact]
    public void AsyncIteratorWithYieldReturn_DoesNotReportSOC024()
    {
        var unit = Parse("import System.Collections.Generic;\n"
                         + "async func Values() -> IAsyncEnumerable<i32> {\n"
                         + "    yield return 1;\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.DoesNotContain(messages, m => m.Text.StartsWith("SOC024", StringComparison.Ordinal));
    }

    [Fact]
    public void PreferCancellationTokenOverload_ReportsBuiltInSOC035Warning()
    {
        var unit = Parse(
            "func Load(path: string) -> i32 { return 1; }\n"
            + "func Load(path: string, cancellationToken: System.Threading.CancellationToken) -> i32 { return 2; }\n"
            + "async func Work(cancellationToken: System.Threading.CancellationToken) -> System.Threading.Tasks.Task {\n"
            + "    let value = Load(\"a\");\n    return;\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        var message = Assert.Single(messages, m => m.Text.StartsWith("SOC035", StringComparison.Ordinal));
        Assert.Equal(MessageSeverity.Warning, message.Severity);
        Assert.Contains("Load", message.Text);
    }

    [Fact]
    public void AsyncFunctionWithAwait_DoesNotReportSOC024()
    {
        var unit = Parse("async func Work() -> System.Threading.Tasks.Task {\n"
                         + "    await System.Threading.Tasks.Task::Delay(1);\n    return;\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.DoesNotContain(messages, m => m.Text.StartsWith("SOC024", StringComparison.Ordinal));
    }

    // A finding carries the line and column of its span, so a build message points at the right place.
    [Fact]
    public void Finding_CarriesItsLineAndColumn()
    {
        var assembly = typeof(RejectBadNames).Assembly.Location;
        var unit = Parse("let A: i32;\nlet B: i32;\n");

        // The test rule reports the span (0, 1): the first character of the first line.
        var messages = AnalyzerRunner.Run([unit], [assembly]);
        var message = Assert.Single(messages, m => m.Text.StartsWith("TST001", StringComparison.Ordinal));

        Assert.NotNull(message.Range);
        Assert.Equal(1, message.Range.StartLineNumber);
        Assert.Equal(1, message.Range.StartColumnNumber);
    }

    // The severity an .editorconfig sets for the file applies to the build too, so a rule set to none is silenced.
    [Fact]
    public void EditorConfigSilencesARuleForTheFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"analyzer_cfg_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, ".editorconfig"),
            "root = true\n[*.scs]\nsocordia_diagnostic.TST001.severity = none\n");
        var path = Path.Combine(dir, "app.scs");
        File.WriteAllText(path, "let A: i32;\n");

        var messages = AnalyzerRunner.Run([CompilationUnit.FromFile(path)], [typeof(RejectBadNames).Assembly.Location]);

        Assert.DoesNotContain(messages, m => m.Text.StartsWith("TST001", StringComparison.Ordinal));
    }

    // A lambda in a loop that reads the loop variable shares it across iterations, so SOC032 reports it.
    [Fact]
    public void LambdaInLoop_CapturingTheLoopVariable_ReportsSOC032()
    {
        var unit = Parse("import System;\nfunc main() {\n"
                         + "    let fs: Func<i32>[] = [];\n"
                         + "    for i in 0..3 {\n        let f: Func<i32> = () => i;\n    }\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.Contains(messages, m => m.Text.StartsWith("SOC032", StringComparison.Ordinal));
    }

    // A variable declared in the loop body is new on every iteration, so a lambda that reads it is not reported.
    [Fact]
    public void LambdaInLoop_CapturingAVariableDeclaredInTheBody_IsNotReported()
    {
        var unit = Parse("import System;\nfunc main() {\n"
                         + "    for i in 0..3 {\n        let value: i32 = i;\n"
                         + "        let f: Func<i32> = () => value;\n    }\n}\n");

        var messages = AnalyzerRunner.Run([unit], []);

        Assert.DoesNotContain(messages, m => m.Text.StartsWith("SOC032", StringComparison.Ordinal));
    }
}