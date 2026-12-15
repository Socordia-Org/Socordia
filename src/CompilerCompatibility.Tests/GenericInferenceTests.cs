using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A generic constructor call without written type arguments (`List::new()`) takes them from the target type or
// infers them from the constructor arguments.
public class GenericInferenceTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-inference.scs"),
            null, null, "GenericInferenceTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void ListDeclaration_InfersTypeArgumentsFromTheDeclaredType()
    {
        Assert.Equal(42, Call("listDeclaration"));
    }

    [Fact]
    public void ListReturn_InfersTypeArgumentsFromTheReturnType()
    {
        var created = Assert.IsType<List<string>>(Call("createList"));

        Assert.Empty(created);
        Assert.Equal("returned", Call("listReturn"));
    }

    [Fact]
    public void Dictionary_InfersTypeArgumentsFromTheDeclaredType()
    {
        Assert.Equal(42, Call("dictionary"));
    }

    [Fact]
    public void Assignment_InfersTypeArgumentsFromTheVariableType()
    {
        Assert.Equal(1, Call("assignment"));
    }

    [Fact]
    public void FieldAssignment_InfersTypeArgumentsFromTheFieldType()
    {
        Assert.Equal(2, Call("bagCount"));
    }

    [Fact]
    public void CallArgument_InfersTypeArgumentsFromTheParameterType()
    {
        Assert.Equal(1, Call("inferredFromArgument"));
        Assert.Equal(1, Call("inferredFromMethodArgument"));
    }
}
