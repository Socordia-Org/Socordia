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

    // A call through a delegate variable is checked against Invoke, so a wrong count or wrong types are reported.
    [Fact]
    public void CallWithWrongArgumentCount_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "delegate-argument-count.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("The delegate takes 1 argument(s), but 2 were given", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CallWithWrongArgumentType_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "delegate-argument-type.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("The arguments do not match the parameter types of the delegate", ex.Message,
            StringComparison.Ordinal);
    }

    // A function of the right name but another signature is named with both signatures, not reported as not found.
    [Fact]
    public void FunctionWithOtherSignature_IsReportedWithBothSignatures()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "delegate-function-mismatch.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("Function 'text' does not match delegate 'Transform'", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Function text not found", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Function t not found", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FunctionPassedAsDelegateArgument_IsInvokedByTheCallee()
    {
        Assert.Equal(7, Call("passedFunction"));
    }
}


