using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ConstructorDestructorTests
{
    private static Type CompileResource()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "constructor-destructor.scs"));

        return Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Resource");
    }

    // A constructor is the runtime's .ctor, so it carries the special-name flags and takes the declared parameters.
    [Fact]
    public void Constructor_IsEmittedAsCtor()
    {
        var resource = CompileResource();

        // The compiler also gives a class a parameterless constructor, so the declared one is the one with a parameter.
        var ctor = Assert.Single(resource.GetConstructors(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly),
            candidate => candidate.GetParameters().Length == 1);

        Assert.Equal(".ctor", ctor.Name);
        Assert.True(ctor.IsSpecialName);
        Assert.Equal(1, ctor.GetParameters().Length);
        Assert.Equal("String", ctor.GetParameters()[0].ParameterType.Name);
    }

    // A real destructor must be callable, and the collector must not treat it as a finalizer.
    [Fact]
    public void Destructor_IsAnOrdinaryCallableMethod()
    {
        var resource = CompileResource();

        var dtor = resource.GetMethod("dtor", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.NotNull(dtor);
        Assert.False(dtor!.IsVirtual);
        Assert.False(dtor.IsSpecialName);
        Assert.Equal(0, dtor.GetParameters().Length);
    }

    // Only the finalizer is the runtime's Finalize override, which the collector calls.
    [Fact]
    public void Finalizer_OverridesFinalize()
    {
        var resource = CompileResource();

        var finalize = resource.GetMethod("Finalize",
            BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.NotNull(finalize);
        Assert.True(finalize!.IsVirtual);
        Assert.True(finalize.IsFamily);
    }
}
