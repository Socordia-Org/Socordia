using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A lambda is a delegate built from a synthetic static method. Calling the delegate through its variable runs that method.
public class LambdaExecutionTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "lambda.scs"),
            null, null, "LambdaExecutionTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void TwoParameterLambda_RunsItsBody()
    {
        Assert.Equal(5, Call("addTwoAndThree"));
    }

    [Fact]
    public void OneParameterLambda_RunsItsBody()
    {
        Assert.Equal(16, Call("squareOfFour"));
    }
}
