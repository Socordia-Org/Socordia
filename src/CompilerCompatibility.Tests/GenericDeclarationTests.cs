using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Generic classes and structs declared in Socordia: their type parameters are in scope for fields and members, and
// usages instantiate the definition like a generic type of the runtime.
public class GenericDeclarationTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-declarations.scs"),
            null, null, "GenericDeclarationTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object? Call(string name) =>
        Named("Globals").GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

    [Fact]
    public void GenericClass_IsEmittedAsGenericTypeDefinition()
    {
        var definition = Named("AutoBox`1");

        Assert.True(definition.IsGenericTypeDefinition);
        Assert.Equal("T", Assert.Single(definition.GetGenericArguments()).Name);
    }

    [Fact]
    public void GenericClass_IsUsableWithExplicitTypeArguments()
    {
        Assert.Equal("explicit", Call("autoBoxExplicit"));
        Assert.Equal(42, Call("autoBoxTarget"));
    }

    [Fact]
    public void GenericClass_InferencesTypeArgumentsFromConstructorArguments()
    {
        Assert.Equal("inferred", Call("autoBoxInferred"));
        Assert.Equal("a", Call("multiBox"));
    }

    [Fact]
    public void GenericClass_NestsGenericTypeArguments()
    {
        Assert.Equal("inner", Call("autoBoxNested"));
    }

    [Fact]
    public void GenericClass_WithWrittenConstructorAndMethods_Works()
    {
        Assert.Equal(42, Call("explicitBox"));
    }

    [Fact]
    public void GenericStruct_IsUsableAndItsMembersSeeTheTypeArguments()
    {
        Assert.Equal(3, Call("pairExplicit"));
        Assert.Equal("y", Call("pairInferred"));
        Assert.Equal(0, Call("pairDefault"));
        Assert.Equal("changed", Call("pairSet"));
    }

    [Fact]
    public void GenericClass_WithPrimaryConstructor_Works()
    {
        Assert.Equal("held", Call("holderValue"));
    }
}
