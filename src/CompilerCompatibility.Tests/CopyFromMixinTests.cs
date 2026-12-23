using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `includes CopyFrom` sets every field of the receiver to the field of another value. The receiver stays the same
// instance, and the other value is left unchanged.
public class CopyFromMixinTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "copy-from.scs"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "CopyFrom.scs")
        ], "--root-namespace", "CopyFromMixinTestOut", "--output-type", "Library")));

    private static Type Point => Compiled.Value.GetTypes().Single(type => type.Name == "Point");

    private static object New(params object[] arguments) =>
        Point.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    private static object? Field(object instance, string name) =>
        Point.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(instance);

    [Fact]
    public void CopyFrom_SetsTheFieldsOfTheReceiver()
    {
        var receiver = New(1, 2);
        var other = New(3, 4);

        Point.GetMethod("CopyFrom", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(receiver, [other]);

        Assert.Equal(3, Field(receiver, "X"));
        Assert.Equal(4, Field(receiver, "Y"));
    }

    [Fact]
    public void CopyFrom_LeavesTheOtherValueUnchanged()
    {
        var receiver = New(1, 2);
        var other = New(3, 4);

        Point.GetMethod("CopyFrom", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(receiver, [other]);

        Assert.Equal(3, Field(other, "X"));
        Assert.Equal(4, Field(other, "Y"));
    }
}
