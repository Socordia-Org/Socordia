using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Deconstruct` is the counterpart of C#'s deconstruction: it hands the values of the instance's fields to variables
// of the caller, in declaration order.
public class DeconstructMixinTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "deconstruct.scs"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins",
                "Deconstruct.scs")
        ], "--root-namespace", "DeconstructMixinTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    // The parameters are `out` parameters of the field types, so a caller hands over variables it keeps.
    [Fact]
    public void Deconstruct_TakesOneOutParameterPerField()
    {
        var method = Compiled.Value.GetTypes().Single(type => type.Name == "Point")
            .GetMethod("Deconstruct", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!;

        Assert.Equal<string>(["Int32&", "Int32&"],
            [.. method.GetParameters().Select(parameter => parameter.ParameterType.Name)]);
        Assert.All(method.GetParameters(), parameter => Assert.True(parameter.IsOut));
    }

    // The values are the fields of the instance the call is made on.
    [Fact]
    public void Deconstruct_HandsTheFieldValuesOfTheInstance()
    {
        Assert.Equal(34, Call("deconstructedPoint"));
        Assert.Equal("Ada", Call("deconstructedPerson"));
        Assert.Equal(36, Call("deconstructedAge"));
    }

    [Fact]
    public void Deconstruct_ReadsTheFieldsOfEachInstance()
    {
        Assert.Equal(78, Call("deconstructedOther"));
    }
}
