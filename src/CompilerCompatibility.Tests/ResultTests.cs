using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Result<T, E> from Socordia.Base: a success holds a value, a failure holds an error, and the helpers move between them.
public class ResultTests
{
    private static readonly string Base =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", "Result.scs");
    private static readonly string BaseFunctions =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", "Result.implementation.scs");

    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "result.scs"),
            Base,
            BaseFunctions
        ], "--root-namespace", "ResultTestOut")));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void Ok_Unwrap_ReturnsTheValue()
    {
        Assert.Equal(7, Call("okValue"));
    }

    [Fact]
    public void Err_IsFailure()
    {
        Assert.Equal(true, Call("errorCheck"));
    }

    [Fact]
    public void Err_UnwrapOr_ReturnsTheFallback()
    {
        Assert.Equal(42, Call("unwrapOrFallback"));
    }

    [Fact]
    public void Ok_Map_AppliesTheMapper()
    {
        Assert.Equal(10, Call("mappedValue"));
    }

    [Fact]
    public void Err_AndThen_KeepsTheFirstError()
    {
        Assert.Equal("first", Call("chainedFailure"));
    }

    [Fact]
    public void Wrap_OfAWorkingMethod_ReturnsOk()
    {
        Assert.Equal(7, Call("wrappedOk"));
    }

    [Fact]
    public void Wrap_OfAThrowingMethod_ReturnsFailure()
    {
        Assert.Equal(true, Call("wrappedFailure"));
    }
}


