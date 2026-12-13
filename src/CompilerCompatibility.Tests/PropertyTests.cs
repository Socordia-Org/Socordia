using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A property is a pair of accessors: the getter is `get_X`, the setter is `set_X` with the value as its parameter.
// `instance.X` reads through the getter, `instance.X = value` writes through the setter.
public class PropertyTests
{
    private static (Type Box, Type Globals) Compile()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "properties.scs"));
        var assembly = Assembly.LoadFrom(dll);

        return (assembly.GetTypes().Single(type => type.Name == "Box"),
            assembly.GetTypes().Single(type => type.Name == "Globals"));
    }

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single()
            .Invoke(arguments);

    private static int Call(Type globals, string name, params object[] arguments) =>
        (int)globals.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, arguments)!;

    // The property has the accessor it declares and the type of the property.
    [Fact]
    public void Property_EmitsItsAccessors()
    {
        var (box, _) = Compile();

        var getter = box.GetMethod("get_Doubled", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(getter);
        Assert.Equal(typeof(int), getter!.ReturnType);
        Assert.Empty(getter.GetParameters());

        var setter = box.GetMethod("set_Value", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(setter);
        Assert.Equal(typeof(void), setter!.ReturnType);
        Assert.Equal(typeof(int), setter.GetParameters().Single().ParameterType);
    }

    // `box.Doubled` reads through the getter, which computes the value from the field.
    [Fact]
    public void ReadOnlyProperty_IsReadThroughTheGetter()
    {
        var (box, globals) = Compile();

        Assert.Equal(14, Call(globals, "readDoubled", New(box, 7)));
    }

    // `box.Value = 5` writes through the setter, and the next read sees the new value.
    [Fact]
    public void ReadWriteProperty_WritesAndReadsTheValue()
    {
        var (box, globals) = Compile();
        var instance = New(box, 7);

        Assert.Equal(7, Call(globals, "readValue", instance));

        globals.GetMethod("writeValue", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [instance, 42]);

        Assert.Equal(42, box.GetField("Raw", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(instance));
        Assert.Equal(42, Call(globals, "readValue", instance));
    }
}
