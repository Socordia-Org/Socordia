using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A type that implements an interface is usable as that interface from Socordia code, and `System.IComparable` makes
// the member reachable that takes an `obj` and unpacks it with `as`.
public class InterfaceFromSourceTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "interface-from-source.scs"))));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    private static object? Call(string name, params object[] arguments) =>
        Named("Globals").GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments);

    // A class is widened to the interface it implements, in a variable and in an argument.
    [Fact]
    public void ImplementingType_IsUsableAsTheInterface()
    {
        var square = New(Named("Square"), 6);

        Assert.Equal(36, Call("areaThroughInterface", square));
        Assert.Equal(36, Call("areaOf", square));
    }

    // An interface of the runtime with a member that takes an `obj`: the argument is unpacked with `as`.
    [Fact]
    public void RuntimeInterface_IsImplementable()
    {
        var sorted = Named("Sorted");

        Assert.Contains(typeof(IComparable), sorted.GetInterfaces());
        Assert.Equal(4, Call("compareByInterface", New(sorted, 7), New(sorted, 3)));
        Assert.Equal(-4, Call("compareByInterface", New(sorted, 3), New(sorted, 7)));
    }

    // A reference of another type becomes none when it is asked for an interface it does not implement.
    [Fact]
    public void As_YieldsNoneForAnInterfaceTheTypeDoesNotImplement()
    {
        var square = New(Named("Square"), 6);

        Assert.Same(square, Call("shapeOf", square));
        Assert.Null(Call("shapeOf", New(Named("Sorted"), 1)));
    }
}
