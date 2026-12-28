using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Option and Result hold their methods in an implement block, and unwrap through `Unwrap`. An empty option or a failed
// result throws, as `Unwrap` does.
public class UnpackingTests
{
    private static readonly string Base =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", "Option.scs");

    private static readonly string OptionMethods =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", "Option.implementation.scs");

    private static readonly string ResultBase =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", "Result.scs");

    private static readonly string ResultMethods =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", "Result.implementation.scs");

    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unpacking.scs"),
            Base,
            OptionMethods,
            ResultBase,
            ResultMethods
        ], "--root-namespace", "UnpackingTestOut")));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void Option_Unpack_ReturnsTheValue()
    {
        Assert.Equal(7, Call("someValue"));
    }

    [Fact]
    public void Option_UnpackEmpty_Throws()
    {
        var exception = Assert.Throws<TargetInvocationException>(() => Call("noneUnpack"));
        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }

    [Fact]
    public void Result_Unpack_ReturnsTheValueOfASuccess()
    {
        Assert.Equal(5, Call("okValue"));
    }

    [Fact]
    public void Result_UnpackFailure_Throws()
    {
        var exception = Assert.Throws<TargetInvocationException>(() => Call("errUnpack"));
        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }
}
