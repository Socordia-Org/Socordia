using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A sealed class cannot be a base class. Inside its assembly any other class can inherit, and a class that is both abstract
// and sealed is an error, except for a static class, which the language already declares sealed and abstract.
public class SealedClassTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "sealed-classes.scs"),
            null, null, "SealedClassTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void SealedClass_IsEmittedAsSealed()
    {
        var leaf = Compiled.Value.GetTypes().Single(type => type.Name == "Leaf");

        Assert.True(leaf.IsSealed);
    }

    // Inheritance inside the assembly works, and so does a static class: sound 1 + legs 4 + twice(3) 6 = 11.
    [Fact]
    public void InheritanceInsideTheAssembly_AndStaticClass_StillWork()
    {
        Assert.Equal(11, Call("probe"));
    }

    [Fact]
    public void InheritingFromASealedClass_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "inherit-sealed.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("Class 'Child' cannot inherit from sealed class 'Leaf'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AbstractSealedClass_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "abstract-sealed.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("Class 'Both' cannot be both abstract and sealed", ex.Message, StringComparison.Ordinal);
    }
}
