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
            .Single(constructor => constructor.GetParameters().Length > 0)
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
