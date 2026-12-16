using System.Reflection;
using System.Runtime.Versioning;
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

    // The task accepts the full framework reference list of the selected target framework and still compiles
    // a source that calls into the framework. Guards the task path; it does not prove the references are needed.
    [Fact]
    public void FrameworkReferenceList_FromTargetPack_CompilesFrameworkCall()
    {
        var packRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "dotnet", "packs", "Microsoft.NETCore.App.Ref");
        var tfm = "net" + Environment.Version.Major + ".0";
        var refDir = Directory.GetDirectories(packRoot).Select(d => Path.Combine(d, "ref", tfm)).FirstOrDefault(Directory.Exists);
        Assert.NotNull(refDir);

        Microsoft.Build.Utilities.TaskItem[] references =
            [.. Directory.GetFiles(refDir!, "*.dll").Select(f => new Microsoft.Build.Utilities.TaskItem(f))];
        var engine = new FakeEngine();
        var task = new Socordia.Build.Tasks.SocordiaBuildTask
        {
            BuildEngine = engine,
            SourceFiles = [new Microsoft.Build.Utilities.TaskItem(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "framework-call.scs"))],
            OutputPath = Path.Combine(Path.GetTempPath(), $"sdk_{Guid.NewGuid():N}.dll"),
            ReferencePaths = references,
            RootNamespace = "Out",
            Version = "1.0",
            Configuration = "Debug",
            OptimizeLevel = "O0",
        };

        Assert.True(task.Execute());
        Assert.Equal(0, engine.ErrorCount);
    }

    // A project lists an analyzer assembly; the task runs it, and its finding is logged as a build warning.
    [Fact]
    public void ListedAnalyzer_ReportsItsFindingAsAWarning()
    {
        var engine = new FakeEngine();
        var analyzer = typeof(AnalyzerRunnerTests).Assembly.Location;
        var task = TaskFor("hello.scs", engine);
        task.Analyzers = [new Microsoft.Build.Utilities.TaskItem(analyzer)];

        task.Execute();

        Assert.Contains(engine.Warnings, warning => warning.Contains("TST001", StringComparison.Ordinal));
    }

    // Only the socordia folder of a package counts: an analyzer shipped in another folder is not loaded.
    [Fact]
    public void PackageAnalyzer_OutsideTheSocordiaFolder_IsNotLoaded()
    {
        var engine = new FakeEngine();
        var task = TaskFor("hello.scs", engine);
        task.ResolvedAnalyzers = [new Microsoft.Build.Utilities.TaskItem(@"C:\pkg\analyzers\dotnet\cs\Rules.dll")];

        task.Execute();

        Assert.DoesNotContain(engine.Warnings, warning => warning.Contains("TST001", StringComparison.Ordinal));
    }

    // The logical name from the MSBuild pipeline wins over the file name, as it does for the C# compiler.
    [Fact]
    public void EmbeddedResource_WithLogicalName_IsStoredUnderThatName()
    {
        var resource = Path.Combine(Path.GetTempPath(), $"sdk_res_{Guid.NewGuid():N}.txt");
        File.WriteAllText(resource, "logical-content");
        try
        {
            var item = new Microsoft.Build.Utilities.TaskItem(resource);
            item.SetMetadata("LogicalName", "My.Namespace.data.txt");
            var engine = new FakeEngine();
            var task = TaskFor("hello.scs", engine);
            task.RootNamespace = $"ResOut{Guid.NewGuid():N}";
            task.EmbeddedResources = [item];

            Assert.True(task.Execute());
            Assert.Equal(0, engine.ErrorCount);

            var asm = System.Reflection.Assembly.LoadFrom(task.OutputPath);
            Assert.Contains("My.Namespace.data.txt", asm.GetManifestResourceNames());
            Assert.DoesNotContain(Path.GetFileName(resource), asm.GetManifestResourceNames());
            using var stream = asm.GetManifestResourceStream("My.Namespace.data.txt")!;
            Assert.Equal("logical-content", new StreamReader(stream).ReadToEnd());
        }
        finally
        {
            File.Delete(resource);
        }
    }

    // Without a logical name the resource keeps its file name.
    [Fact]
    public void EmbeddedResource_WithoutLogicalName_UsesFileName()
    {
        var resource = Path.Combine(Path.GetTempPath(), $"sdk_res_{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(resource, [1, 2, 3]);
        try
        {
            var engine = new FakeEngine();
            var task = TaskFor("hello.scs", engine);
            task.RootNamespace = $"ResOut{Guid.NewGuid():N}";
            task.EmbeddedResources = [new Microsoft.Build.Utilities.TaskItem(resource)];

            Assert.True(task.Execute());
            Assert.Equal(0, engine.ErrorCount);

            var asm = System.Reflection.Assembly.LoadFrom(task.OutputPath);
            var name = Path.GetFileName(resource);
            Assert.Contains(name, asm.GetManifestResourceNames());
            using var stream = asm.GetManifestResourceStream(name)!;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            Assert.Equal(new byte[] { 1, 2, 3 }, buffer.ToArray());
        }
        finally
        {
            File.Delete(resource);
        }
    }

    // The project's TargetFramework reaches the compiler: normal code can target net10.0 and the assembly carries
    // that framework in its metadata instead of a hard-coded value.
    [Fact]
    public void TargetFramework_Net10_AllowsNormalCode_AndWritesMetadata()
    {
        var engine = new FakeEngine();
        var task = TaskFor("hello.scs", engine);
        task.TargetFramework = "net10.0";
        task.RootNamespace = $"TfmOut{Guid.NewGuid():N}";

        Assert.True(task.Execute());
        Assert.Equal(0, engine.ErrorCount);

        var attribute = Assembly.LoadFrom(task.OutputPath).GetCustomAttribute<TargetFrameworkAttribute>();
        Assert.NotNull(attribute);
        Assert.Equal(".NETCoreApp,Version=v10.0", attribute.FrameworkName);
    }

    // Language features with a minimum target framework are rejected by the build task when the project targets less.
    [Fact]
    public void TargetFramework_Net10_RejectsAsyncAwait()
    {
        var engine = new FakeEngine();
        var task = TaskFor("Features/async-await.scs", engine);
        task.TargetFramework = "net10.0";
        task.OutputType = "Library";

        Assert.False(task.Execute());
        Assert.Contains("async/await requires target framework net11.0 or later", engine.LastError);
    }

    // The assembly name comes from the root namespace and its version from the project's Version, with a pre-release
    // suffix dropped, since an assembly version has four numeric parts.
    [Fact]
    public void AssemblyNameAndVersion_ComeFromTheProject()
    {
        var engine = new FakeEngine();
        var task = TaskFor("hello.scs", engine);
        task.RootNamespace = $"MetaOut{Guid.NewGuid():N}";
        task.Version = "2.3.4-beta";

        Assert.True(task.Execute());
        Assert.Equal(0, engine.ErrorCount);

        var name = Assembly.LoadFrom(task.OutputPath).GetName();
        Assert.Equal(task.RootNamespace, name.Name);
        Assert.Equal(new Version(2, 3, 4, 0), name.Version);
    }

    [Fact]
    public void TargetFramework_Net11_CompilesAsyncAwait_AndWritesMetadata()
    {
        var engine = new FakeEngine();
        var task = TaskFor("Features/async-await.scs", engine);
        task.TargetFramework = "net11.0";
        task.OutputType = "Library";
        task.RootNamespace = $"TfmAsyncOut{Guid.NewGuid():N}";

        Assert.True(task.Execute());
        Assert.Equal(0, engine.ErrorCount);

        var attribute = Assembly.LoadFrom(task.OutputPath).GetCustomAttribute<TargetFrameworkAttribute>();
        Assert.NotNull(attribute);
        Assert.Equal(".NETCoreApp,Version=v11.0", attribute.FrameworkName);
    }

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
        Assert.Contains("Type mismatch", engine.LastError);
    }

    [Fact]
    public void EmptySource_IsAValidLibrary_WithoutErrors()
    {
        // An empty file has no declarations, which is a valid library. It needs no entry point.
        var engine = new FakeEngine();
        var task = TaskFor("empty.scs", engine);
        task.OutputType = "Library";

        Assert.True(task.Execute());
        Assert.Equal(0, engine.ErrorCount);
    }

    [Fact]
    public void EmptySource_IsNotAValidProgram_WithoutMain()
    {
        var engine = new FakeEngine();

        Assert.False(TaskFor("empty.scs", engine).Execute());
        Assert.Contains("main", engine.LastError);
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
    public List<string> Warnings { get; } = [];

    public bool BuildProjectFile(string projectFileName, string[] targetNames, System.Collections.IDictionary globalProperties, System.Collections.IDictionary targetOutputs) => true;
    public void LogCustomEvent(Microsoft.Build.Framework.CustomBuildEventArgs e) { }
    public void LogErrorEvent(Microsoft.Build.Framework.BuildErrorEventArgs e) { ErrorCount++; LastError = e.Message ?? ""; }
    public void LogMessageEvent(Microsoft.Build.Framework.BuildMessageEventArgs e) { }
    public void LogWarningEvent(Microsoft.Build.Framework.BuildWarningEventArgs e) { Warnings.Add(e.Message ?? ""); }
}
