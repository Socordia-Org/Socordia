using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Option<T> from Socordia.Base: a present value or no value, with helpers that keep the missing case explicit.
public class OptionTests
{
    private static readonly string Base =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", "Option.scs");
    private static readonly string BaseFunctions =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", "Option.implementation.scs");

    private static readonly string Parsing =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Values", "Parsing.scs");

    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "option.scs"),
            Base,
            BaseFunctions,
            Parsing
        ], "--root-namespace", "OptionTestOut")));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void Some_Unwrap_ReturnsTheValue()
    {
        Assert.Equal(7, Call("someValue"));
    }

    [Fact]
    public void None_IsNone()
    {
        Assert.Equal(true, Call("noneCheck"));
    }

    [Fact]
    public void None_UnwrapOr_ReturnsTheFallback()
    {
        Assert.Equal(42, Call("noneUnwrapOr"));
    }

    [Fact]
    public void Some_Map_AppliesTheMapper()
    {
        Assert.Equal(10, Call("mappedValue"));
    }

    [Fact]
    public void None_Map_StaysEmpty()
    {
        Assert.Equal(true, Call("mappedNone"));
    }

    [Fact]
    public void Some_AndThen_ReturnsTheNextOption()
    {
        Assert.Equal(6, Call("chainedSome"));
    }

    [Fact]
    public void None_AndThen_StaysEmpty()
    {
        Assert.Equal(true, Call("chainedNone"));
    }

    [Fact]
    public void None_OrElse_ReturnsTheFallback()
    {
        Assert.Equal(9, Call("orElseFallback"));
    }

    [Fact]
    public void Some_ReferenceType_ReturnsTheValue()
    {
        Assert.Equal("value", Call("someReference"));
    }

    [Fact]
    public void None_ReferenceType_IsNone()
    {
        Assert.Equal(true, Call("noneReference"));
    }

    [Fact]
    public void None_Unwrap_Throws()
    {
        var exception = Assert.Throws<TargetInvocationException>(() => Call("unwrapNone"));
        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }

    [Fact]
    public void Wrap_OfAWorkingMethod_ReturnsSome()
    {
        Assert.Equal(7, Call("wrappedSome"));
    }

    [Fact]
    public void Wrap_OfAThrowingMethod_ReturnsNone()
    {
        Assert.Equal(true, Call("wrappedNone"));
    }

    [Fact]
    public void ParseInt32_ValidText_ReturnsSome()
    {
        Assert.Equal(42, Call("parsedInt"));
    }

    [Fact]
    public void ParseInt32_InvalidText_ReturnsNone()
    {
        Assert.Equal(true, Call("parsedIntInvalid"));
    }
}


