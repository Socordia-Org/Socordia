using System.Reflection;
using System.Runtime.Versioning;
using Xunit;

namespace CompilerCompatibility.Tests;

internal sealed class FakeEngine : Microsoft.Build.Framework.IBuildEngine
{
    public bool ContinueOnError => false;
    public int LineNumberOfTaskNode => 0;
    public int ColumnNumberOfTaskNode => 0;
    public string ProjectFileOfTaskNode => "";
    public int ErrorCount { get; private set; }
    public string LastError { get; private set; } = "";
    public List<string> Warnings { get; } = [];

    public bool BuildProjectFile(string projectFileName, string[] targetNames, System.Collections.IDictionary globalProperties, System.Collections.IDictionary targetOutputs) => true;
    public void LogCustomEvent(Microsoft.Build.Framework.CustomBuildEventArgs e) { }
    public void LogErrorEvent(Microsoft.Build.Framework.BuildErrorEventArgs e) { ErrorCount++; LastError = e.Message ?? ""; }
    public void LogMessageEvent(Microsoft.Build.Framework.BuildMessageEventArgs e) { }
    public void LogWarningEvent(Microsoft.Build.Framework.BuildWarningEventArgs e) { Warnings.Add(e.Message ?? ""); }
}
