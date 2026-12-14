using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A struct always has a parameterless constructor, so `Point::new()` builds the instance with zeroed fields.
public class StructConstructorTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "struct-constructor.scs"))));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static int Call(string name) => (int)Named("Globals")
        .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
        .Invoke(null, null)!;

    private static string[] ConstructorShapes(Type type) =>
    [
        .. type
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(ctor => "(" + string.Join(",", ctor.GetParameters().Select(p => p.ParameterType.Name)) + ")")
            .OrderBy(shape => shape)
    ];

    // A struct without a constructor gets both: one per field and a parameterless one.
    [Fact]
    public void StructWithoutConstructor_GetsAParameterlessConstructor()
    {
        Assert.Equal(["()", "(Int32,Int32)"], ConstructorShapes(Named("Point")));

        Assert.Equal(0, Call("zeroFields"));
        Assert.Equal(7, Call("withArguments"));
    }

    // A struct without fields has nothing to pass, so the parameterless one is all it has.
    [Fact]
    public void StructWithoutFields_HasOnlyTheParameterlessConstructor()
    {
        Assert.Equal(["()"], ConstructorShapes(Named("Empty")));

        Assert.Equal(1, Call("emptyNew"));
    }
}