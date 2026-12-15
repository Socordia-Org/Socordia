using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `includes Copy` gives the type a copy constructor and `Copy`, the pair a C# record gets from the compiler. The copy
// reads the fields of the original, so a type with a constructor of its own is copied without passing values through it.
public class CopyMixinTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "copy.scs"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "Copy.scs")
        ], "--root-namespace", "CopyMixinTestOut", "--output-type", "Library")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    private static int Call(string name)
    {
        var globals = Named("Globals");

        return (int)globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
    }

    // `Copy` returns a second instance with the same values, not the same instance.
    [Fact]
    public void Copy_ReturnsTheSameValues()
    {
        var type = Named("Point");
        var point = New(type, 3, 4);

        var copy = type.GetMethod("Copy", BindingFlags.Public | BindingFlags.Instance)!.Invoke(point, null);

        Assert.NotSame(point, copy);
        Assert.Equal(3, type.GetField("X")!.GetValue(copy));
        Assert.Equal(4, type.GetField("Y")!.GetValue(copy));
    }

    // The copy constructor takes the original, so a caller can use it without `Copy`.
    [Fact]
    public void CopyConstructor_TakesTheOriginal()
    {
        var type = Named("Point");

        Assert.Contains(type.GetConstructors(), ctor =>
            ctor.GetParameters() is [var only] && only.ParameterType == type);

        Assert.Equal(5, Call("copyByConstructor"));
    }

    // A type with a constructor of its own keeps it: the copy constructor is added beside it, and the field constructor
    // is generated as well, because only a written constructor keeps it away.
    [Fact]
    public void TypeWithItsOwnConstructor_KeepsIt()
    {
        Assert.Equal(10, Call("copyOfCustom"));

        var type = Named("Custom");

        Assert.Contains(type.GetConstructors(), ctor => ctor.GetParameters() is [{ ParameterType.Name: "Int32" }]);
    }

    [Fact]
    public void Copy_OfAFieldType_ReadsTheFieldValue()
    {
        Assert.Equal(4, Call("copyOfPoint"));
    }
}