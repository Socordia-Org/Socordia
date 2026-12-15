using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Generic interfaces declared in Socordia: their type parameters are in scope for member signatures, and a class
// can implement a constructed interface with a concrete type argument.
public class GenericInterfaceTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-interfaces.scs"),
            null, null, "GenericInterfaceTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object? Call(string name) =>
        Named("Globals").GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

    [Fact]
    public void GenericInterface_IsEmittedAsGenericTypeDefinition()
    {
        var definition = Named("IBox`1");

        Assert.True(definition.IsInterface);
        Assert.True(definition.IsGenericTypeDefinition);
        Assert.Equal("T", Assert.Single(definition.GetGenericArguments()).Name);
    }

    [Fact]
    public void GenericInterface_MembersUseTheTypeParameters()
    {
        Assert.Equal("boxed", Call("interfaceBox"));
        Assert.Equal(1, Call("interfacePair"));
        Assert.Equal(9, Call("genericClassInterface"));
        Assert.Equal("bounded", Call("boundedBox"));
        Assert.Equal("read", Call("inheritedInterface"));
        Assert.Equal("read", Call("inheritedBaseInterface"));
    }
}
