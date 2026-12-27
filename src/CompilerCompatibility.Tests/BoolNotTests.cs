using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `!` on a bool is a logical negation, so its result is a bool and a condition can use it.
public class BoolNotTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "bool-not.scs"),
            null, null, "BoolNotTestOut")));

    private static object? Call(string name, params object[] arguments) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, arguments);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Not_NegatesABool(bool value, bool expected)
    {
        Assert.Equal(expected, Call("negate", value));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Not_Twice_ReturnsTheOriginal(bool value, bool expected)
    {
        Assert.Equal(expected, Call("negateTwice", value));
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public void Not_InACondition_SelectsTheBranch(bool value, int expected)
    {
        Assert.Equal(expected, Call("inCondition", value));
    }
}
