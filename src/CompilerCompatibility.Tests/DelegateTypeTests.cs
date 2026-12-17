using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A delegate declaration is a type whose Invoke has the declared signature. A function name assigned to it is bound to a
// delegate, and calling the variable invokes that function.
public class DelegateTypeTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "delegate-types.scs"),
            null, null, "DelegateTypeTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void DelegateDeclaration_IsADelegateTypeWithTheDeclaredSignature()
    {
        var type = Compiled.Value.GetTypes().Single(candidate => candidate.Name == "Transform");

        Assert.Equal("System.MulticastDelegate", type.BaseType?.FullName);
        var invoke = type.GetMethod("Invoke")!;
        Assert.Equal(typeof(int), invoke.ReturnType);
        Assert.Equal(typeof(int), invoke.GetParameters().Single().ParameterType);
    }

    [Fact]
    public void FunctionAssignedToDelegate_CanBeCalled()
    {
        Assert.Equal(42, Call("assignedFunction"));
    }

    [Fact]
    public void FunctionPassedAsDelegateArgument_IsInvokedByTheCallee()
    {
        Assert.Equal(7, Call("passedFunction"));
    }
}


