using Xunit;

namespace CompilerCompatibility.Tests;

// The MSBuild task must report failure when the compiler logs errors, so a broken source
// fails the build instead of looking successful.
public class BuildTaskTests
{
    [Fact]
    public void SyntaxError_ReportsTaskFailure()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "syntax_error.scs");
        var task = new Socordia.Build.Tasks.SocordiaBuildTask
        {
            BuildEngine = new FakeEngine(),
            SourceFiles = [new Microsoft.Build.Utilities.TaskItem(source)],
            OutputPath = Path.Combine(Path.GetTempPath(), $"sdk_{Guid.NewGuid():N}.dll"),
            ReferencePaths = [],
            RootNamespace = "Out",
            Version = "1.0",
            Configuration = "Debug",
            OptimizeLevel = "O0",
        };

        var ok = task.Execute();

        Assert.False(ok);
    }
}

internal sealed class FakeEngine : Microsoft.Build.Framework.IBuildEngine
{
    public bool ContinueOnError => false;
    public int LineNumberOfTaskNode => 0;
    public int ColumnNumberOfTaskNode => 0;
    public string ProjectFileOfTaskNode => "";
    public bool BuildProjectFile(string projectFileName, string[] targetNames, System.Collections.IDictionary globalProperties, System.Collections.IDictionary targetOutputs) => true;
    public void LogCustomEvent(Microsoft.Build.Framework.CustomBuildEventArgs e) { }
    public void LogErrorEvent(Microsoft.Build.Framework.BuildErrorEventArgs e) { }
    public void LogMessageEvent(Microsoft.Build.Framework.BuildMessageEventArgs e) { }
    public void LogWarningEvent(Microsoft.Build.Framework.BuildWarningEventArgs e) { }
}