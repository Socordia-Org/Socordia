using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// The BCL wrappers of Socordia.Base: file reads return a Result, dictionary lookups return an Option.
public class BclTests
{
    private static string Base(string file) =>
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", file);

    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "bcl-wrappers.scs"),
            Base("Option.scs"),
            Base("Option.implementation.scs"),
            Base("Result.scs"),
            Base("Result.implementation.scs"),
            Base("Bcl.scs")
        ], "--root-namespace", "BclTestOut")));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void DictionaryGet_ExistingKey_ReturnsSome()
    {
        Assert.Equal(1, Call("dictionaryHit"));
    }

    [Fact]
    public void DictionaryGet_MissingKey_ReturnsNone()
    {
        Assert.Equal(true, Call("dictionaryMiss"));
    }

    [Fact]
    public void ReadFileText_MissingFile_ReturnsFailure()
    {
        Assert.Equal(true, Call("readMissingFile"));
    }
}
