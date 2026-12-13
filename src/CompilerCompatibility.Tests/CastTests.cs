using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `value as Type` asks the runtime for the type: a reference that does not fit becomes none, a boxed value is
// unpacked, and a value type reaches `obj` by being boxed.
public class CastTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "casts.scs"))));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object? Call(string name, params object[] arguments) =>
        Named("Globals").GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments);

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    // A boxed value is unpacked, so the fields of the box are reachable again.
    [Fact]
    public void As_UnpacksABoxedValue()
    {
        var point = New(Named("Point"));
        Named("Point").GetField("X")!.SetValue(point, 3);
        Named("Point").GetField("Y")!.SetValue(point, 4);

        Assert.Equal(7, Call("unboxPoint", point));
    }

    // A value type has no none, so the box of another type throws instead of yielding a missing value.
    [Fact]
    public void As_ThrowsWhenTheBoxHoldsAnotherType()
    {
        var ex = Assert.ThrowsAny<Exception>(() => Call("unboxPoint", New(Named("Box"), 5)));

        Assert.Equal("InvalidCastException", ex.InnerException!.GetType().Name);
    }

    // A reference of the requested type is returned itself, not a copy.
    [Fact]
    public void As_KeepsAReferenceOfTheSameType()
    {
        var box = New(Named("Box"), 5);

        Assert.Same(box, Call("downcastBox", box));
        Assert.Same(box, Call("sameType", box));

        // A cast to a class that fits yields the reference, so the fields are reachable as before.
        Assert.Equal("5", Call("unboxToString", New(Named("Box"), 5)));
    }

    // A reference of another type becomes none, so the caller can test it.
    [Fact]
    public void As_YieldsNoneWhenTheTypeDoesNotFit()
    {
        var box = New(Named("Box"), 5);

        Assert.Null(Call("downcastLabel", box));
        Assert.Null(Call("missingBox"));
    }

    // A value type turns into a reference by being boxed, and the box keeps its fields.
    [Fact]
    public void As_BoxesAValueType()
    {
        var point = New(Named("Point"));
        Named("Point").GetField("X")!.SetValue(point, 3);

        var boxed = Call("boxStruct", point);

        Assert.Equal("Point", boxed!.GetType().Name);
        Assert.Equal(3, Named("Point").GetField("X")!.GetValue(boxed));
    }
}
