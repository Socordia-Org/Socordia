using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Generic free functions and methods declare type parameters and constraints, instantiate explicitly or from the
// arguments, and emit real generic method metadata.
public class GenericFunctionTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-functions.scs"),
            null, null, "GenericFunctionTestOut")));

    private static Type Globals => Compiled.Value.GetTypes().Single(type => type.Name == "Globals");

    private static object? Call(string name) =>
        Globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

    [Fact]
    public void GenericFunctions_CanBeCalledExplicitlyAndInferred()
    {
        Assert.Equal(7, Call("explicitIdentity"));
        Assert.Equal(8, Call("inferredIdentity"));
        Assert.Equal("explicit", Call("explicitString"));
        Assert.Equal("inferred", Call("inferredString"));
        Assert.Equal(9, Call("chainedCall"));
    }

    [Fact]
    public void GenericFunctions_ResolveTypeParametersInBodiesAndConstraints()
    {
        Assert.Equal("local", Call("typedLocalCall"));
        Assert.Equal("second", Call("multipleTypeParameters"));
        Assert.Equal("Tagged", Call("constrained")!.GetType().Name);
        Assert.Equal("Tagged", Call("constrainedExplicit")!.GetType().Name);
    }

    [Fact]
    public void GenericMethods_WorkInImplementAndClassBodies()
    {
        Assert.Equal(42, Call("instanceMethodExplicit"));
        Assert.Equal(43, Call("instanceMethodInferred"));
        Assert.Equal("inside", Call("classBodyMethod"));
        Assert.Equal("Tagged", Call("instanceConstrained")!.GetType().Name);
    }

    [Fact]
    public void GenericMetadata_HasMethodTypeParametersAndConstraints()
    {
        var identity = Globals.GetMethod("identity")!;
        var parameter = Assert.Single(identity.GetGenericArguments());
        Assert.True(parameter.IsGenericMethodParameter);
        Assert.Equal("T", parameter.Name);

        var constrained = Globals.GetMethod("constrainedValue")!;
        var constrainedParameter = Assert.Single(constrained.GetGenericArguments());
        Assert.Contains(constrainedParameter.GetGenericParameterConstraints(), constraint => constraint.Name == "IMarker");

        var container = Compiled.Value.GetType("GenericFunctionTestOut.Container")!;
        var echo = container.GetMethod("Echo")!;
        Assert.True(echo.IsGenericMethodDefinition);
        Assert.Single(echo.GetGenericArguments());
        Assert.True(echo.GetGenericArguments()[0].IsGenericMethodParameter);
    }
}
