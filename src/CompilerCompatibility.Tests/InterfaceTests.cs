using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A member of an interface is emitted as a signature, the implementing type gets a method that the runtime maps to it,
// and a call through the interface is dispatched on the runtime type.
public class InterfaceTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "interface-members.scs"))));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single()
            .Invoke(arguments);

    // The member carries no body, so it is abstract. An abstract method is virtual by definition.
    [Fact]
    public void InterfaceMember_IsEmittedAsAnAbstractVirtualSignature()
    {
        var contract = Named("IShape");

        Assert.True(contract.IsInterface);
        Assert.True(contract.IsAbstract);

        var area = contract.GetMethod("Area", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.NotNull(area);
        Assert.True(area!.IsAbstract);
        Assert.True(area.IsVirtual);
    }

    // The runtime builds the map from a public virtual method with the same name and signature, so the implementing
    // method needs a slot of its own. Without it the assembly does not even load.
    [Fact]
    public void ImplementingType_IsMappedToTheInterfaceMember()
    {
        var contract = Named("IShape");
        var square = Named("Square");

        Assert.Contains(contract, square.GetInterfaces());

        var map = square.GetInterfaceMap(contract);
        var target = Assert.Single(map.TargetMethods);

        Assert.Equal("Area", Assert.Single(map.InterfaceMethods).Name);
        Assert.Equal("Area", target.Name);
        Assert.True(target.IsVirtual);
        Assert.True(target.IsFinal);
    }

    // A call through the interface is dispatched on the runtime type instead of calling the signature.
    [Fact]
    public void CallThroughTheInterface_ReachesTheImplementingMethod()
    {
        var globals = Named("Globals");
        var square = Named("Square");
        var areaOf = globals.GetMethod("areaOf", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal(36, areaOf.Invoke(null, [New(square, 6)]));
        Assert.Equal(81, areaOf.Invoke(null, [New(square, 9)]));
    }

    // The interface of the runtime works the same way: the type claims it and the member is mapped, so the assembly
    // loads and Dispose is the method the runtime finds.
    [Fact]
    public void InterfaceOfTheRuntime_IsImplemented()
    {
        var resource = Named("Resource");

        Assert.Contains(typeof(IDisposable), resource.GetInterfaces());

        var map = resource.GetInterfaceMap(typeof(IDisposable));

        Assert.Equal("Dispose", Assert.Single(map.InterfaceMethods).Name);
        Assert.Equal("Dispose", Assert.Single(map.TargetMethods).Name);
    }
}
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