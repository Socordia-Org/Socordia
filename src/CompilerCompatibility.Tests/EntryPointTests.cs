using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A project that is not a library must declare a free function main as its entry point.
public class EntryPointTests
{
    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Program_WithoutMain_IsRejected()
    {
        var source = Source("func answer() -> i32 { return 42; }");

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("main", error.Message, StringComparison.Ordinal);
        Assert.Contains("library", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Library_WithoutMain_Compiles()
    {
        var source = Source("func answer() -> i32 { return 42; }");

        var dll = CompilerRunner.CompileWith([source], "--output-type", "Library");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void LibraryFlag_WithoutMain_Compiles()
    {
        var source = Source("func answer() -> i32 { return 42; }");

        var dll = CompilerRunner.CompileWith([source], "--library");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void Program_WithFreeMain_SetsEntryPoint()
    {
        var source = Source("func main() { }");

        var dll = CompilerRunner.Compile(source, null, null, $"EntryOut{Guid.NewGuid():N}");
        var entryPoint = Assembly.LoadFrom(dll).EntryPoint;

        Assert.NotNull(entryPoint);
        Assert.Equal("main", entryPoint!.Name);
    }

    [Fact]
    public void ModuleWithFreeMain_SetsEntryPoint()
    {
        var source = Source("module Demo;\nfunc main() { }");

        var dll = CompilerRunner.Compile(source, null, null, $"EntryOut{Guid.NewGuid():N}");
        var entryPoint = Assembly.LoadFrom(dll).EntryPoint;

        Assert.NotNull(entryPoint);
        Assert.Equal("main", entryPoint!.Name);
    }

    [Fact]
    public void ClassMethodNamedMain_DoesNotSatisfyEntryPointRequirement()
    {
        var source = Source("class App { func main() { } }");

        var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("main", error.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(CompilerRunner.CompileWith([source], "--output-type", "Library")));
    }
}
