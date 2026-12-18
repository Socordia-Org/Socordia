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
            CompilerRunner.ProgramGlobals(assembly));
    }

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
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

    // `prop Answer: i32 => 42;` is a getter whose body is the expression.
    [Fact]
    public void ExpressionBody_IsTheGetterBody()
    {
        var (box, globals) = Compile();

        Assert.Equal(42, Call(globals, "readAnswer", New(box, 7)));
    }

    // An auto property stores its value in a field of its own, which the accessors read and write.
    [Fact]
    public void AutoProperty_StoresTheValueBehindTheProperty()
    {
        var (box, globals) = Compile();
        var instance = New(box, 7);

        Assert.Equal(0, Call(globals, "readStored", instance));

        globals.GetMethod("writeStored", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [instance, 99]);

        Assert.Equal(99, Call(globals, "readStored", instance));

        var backing = box.GetField("<Stored>k__BackingField",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(backing);
        Assert.True(backing!.IsPrivate);
        Assert.Equal(99, backing.GetValue(instance));
    }

    // The getter and the setter of one property can be independent: the getter computes, the setter stores the value.
    [Fact]
    public void AutoSetter_NextToAWrittenGetter_UsesItsOwnField()
    {
        var (box, globals) = Compile();
        var instance = New(box, 8);

        Assert.Equal(4, Call(globals, "readHalf", instance));

        globals.GetMethod("writeHalf", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [instance, 3]);

        Assert.Equal(3, box.GetField("<Half>k__BackingField",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(instance));

        // The getter still computes, so the written value does not reach it.
        Assert.Equal(4, Call(globals, "readHalf", instance));
    }
}
