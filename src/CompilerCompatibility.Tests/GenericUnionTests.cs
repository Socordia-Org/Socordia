using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A union with type parameters is a generic struct. Its case types can name the parameters, and a use with type
// arguments such as `Either<i32>` holds the matching case.
public class GenericUnionTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "generic-union.scs"),
            null, null, "GenericUnionTestOut")));

    // Calls the function, then reads the value the returned union holds.
    private static object? Call(string name)
    {
        var union = CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        return union.GetType().GetMethod("get_Value")!.Invoke(union, null);
    }

    [Fact]
    public void ParameterCase_HoldsTheValue()
    {
        Assert.Equal(7, Call("fromNumber"));
    }

    [Fact]
    public void FixedCase_HoldsTheText()
    {
        Assert.Equal("text", Call("fromText"));
    }

    [Fact]
    public void VariableOfTheGenericUnionType_IsHeld()
    {
        Assert.Equal(9, Call("holdInVariable"));
    }

    [Fact]
    public void ParameterOfTheGenericUnionType_PassesTheValueThrough()
    {
        Assert.Equal(11, Call("passThrough"));
    }
}
