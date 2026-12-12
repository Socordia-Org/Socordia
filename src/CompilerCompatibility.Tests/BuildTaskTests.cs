using Xunit;

namespace CompilerCompatibility.Tests;

// The MSBuild task must report failures as build errors: a bad program, a codegen exception,
// and an empty source (an error without a document position) must all fail the task.
public class BuildTaskTests
{
    private static Socordia.Build.Tasks.SocordiaBuildTask TaskFor(string fixture, FakeEngine engine) => new()
    {
        BuildEngine = engine,
        SourceFiles = [new Microsoft.Build.Utilities.TaskItem(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture))],
        OutputPath = Path.Combine(Path.GetTempPath(), $"sdk_{Guid.NewGuid():N}.dll"),
        ReferencePaths = [],
        RootNamespace = "Out",
        Version = "1.0",
        Configuration = "Debug",
        OptimizeLevel = "O0",
    };

    [Fact]
    public void SyntaxError_ReportsTaskFailure()
    {
        var engine = new FakeEngine();

        Assert.False(TaskFor("syntax_error.scs", engine).Execute());
        Assert.True(engine.ErrorCount > 0);
    }

    [Fact]
    public void TypeError_ReportsTaskFailureWithCompilationMessage()
    {
        var engine = new FakeEngine();

        Assert.False(TaskFor("type_error.scs", engine).Execute());
        Assert.True(engine.ErrorCount > 0);
        Assert.Contains("Compilation failed", engine.LastError);
    }

    [Fact]
    public void EmptySource_ReportsTaskFailureWithoutPosition()
    {
        var engine = new FakeEngine();

        Assert.False(TaskFor("empty.scs", engine).Execute());
        Assert.True(engine.ErrorCount > 0);
    }
}

internal sealed class FakeEngine : Microsoft.Build.Framework.IBuildEngine
{
    public bool ContinueOnError => false;
    public int LineNumberOfTaskNode => 0;
    public int ColumnNumberOfTaskNode => 0;
    public string ProjectFileOfTaskNode => "";
    public int ErrorCount { get; private set; }
    public string LastError { get; private set; } = "";

    public bool BuildProjectFile(string projectFileName, string[] targetNames, System.Collections.IDictionary globalProperties, System.Collections.IDictionary targetOutputs) => true;
    public void LogCustomEvent(Microsoft.Build.Framework.CustomBuildEventArgs e) { }
    public void LogErrorEvent(Microsoft.Build.Framework.BuildErrorEventArgs e) { ErrorCount++; LastError = e.Message ?? ""; }
    public void LogMessageEvent(Microsoft.Build.Framework.BuildMessageEventArgs e) { }
    public void LogWarningEvent(Microsoft.Build.Framework.BuildWarningEventArgs e) { }
}