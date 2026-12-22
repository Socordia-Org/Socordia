using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A params parameter is declared as an array and marked with the runtime's ParamArrayAttribute; a call packs the
// arguments beyond the fixed parameters into that array.
public class ParamsTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "params-parameter.scs"))));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static int Call(string name) => (int)Named("Globals")
        .GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
        .Invoke(null, null)!;

    private static ParameterInfo ParamsParameter(string function) => Named("Globals")
        .GetMethod(function, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
        .GetParameters()[^1];

    // The declaration is an array parameter, and the attribute is what a caller from another compilation would need.
    [Fact]
    public void ParamsParameter_IsAnArrayMarkedAsParams()
    {
        var parameter = ParamsParameter("first");

        Assert.Equal("Int32[]", parameter.ParameterType.Name);
        Assert.True(parameter.GetCustomAttributes(typeof(ParamArrayAttribute), false).Length > 0);
    }

    [Fact]
    public void ExtraArguments_AreCollectedInOrder()
    {
        Assert.Equal(7, Call("probeFirst"));
        Assert.Equal(8, Call("probeSecond"));
    }

    // The fixed parameters keep their place; only what follows is packed.
    [Fact]
    public void FixedParameterWithParams_TakesTheRestInTheArray()
    {
        Assert.Equal(105, Call("probePrefix"));
    }

    [Fact]
    public void NoArguments_PassesAnEmptyArray()
    {
        Assert.Equal(1, Call("probeEmpty"));
    }

    [Fact]
    public void ArrayArgument_IsPassedAsTheParamsArray()
    {
        Assert.Equal(4, Call("probeArray"));
    }

    [Fact]
    public void ArgumentOfTheWrongElementType_IsCompilerError()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "params-type-mismatch.scs");

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("No matching overload of 'first'", ex.Message);
    }
}
