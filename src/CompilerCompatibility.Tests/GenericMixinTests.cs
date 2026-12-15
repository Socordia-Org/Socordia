using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A generic mixin declares type parameters that are substituted in its generated body, fields, requirements and
// interfaces when a type includes it with concrete type arguments.
public class GenericMixinTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-mixins.scs"),
            null, null, "GenericMixinTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void GenericMixinMethods_UseTheConcreteTypeArgument()
    {
        Assert.Equal(11, Call("intProduce"));
        Assert.Equal("generic-mixin", Call("stringProduce"));
        Assert.Equal(0, Call("defaultFromMixin"));
    }

    [Fact]
    public void GenericMixinFields_AreAddedWithTheConcreteType()
    {
        Assert.Equal(17, Call("storedValue"));
    }

    [Fact]
    public void GenericMixin_SupportsMultipleAndComplexTypeArguments()
    {
        Assert.Equal(3, Call("pairMixin"));
        Assert.Equal(1, Call("genericArgumentMixin"));
    }
}
