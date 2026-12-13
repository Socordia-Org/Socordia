using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A call used as a value is attached to the block at the place where its value is needed.
public class CallShapeTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "calls.scs"))));

    private static int Call(string name, params object[] arguments) => (int)Compiled.Value
        .GetTypes().Single(type => type.Name == "Globals")
        .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
        .Invoke(null, arguments)!;

    // The value of a call is returned directly.
    [Fact]
    public void Call_InReturnPosition_IsAttached()
    {
        Assert.Equal(5, Call("returningACall", 4));
    }

    // An argument that is a call is emitted before the call that reads its value.
    [Fact]
    public void Call_AsAnArgument_IsAttachedBeforeTheOuterCall()
    {
        Assert.Equal(10, Call("callAsArgument", 4));
        Assert.Equal(10, Call("arithmeticAsArgument", 4));
        Assert.Equal(5, Call("structAsArgument"));
    }

    // A member is called on the result of a call, for a class and for a struct alike.
    [Fact]
    public void Member_IsCalledOnTheResultOfACall()
    {
        Assert.Equal(9, Call("memberOnAResult"));
        Assert.Equal(9, Call("structReceiverIsACall"));
    }

    // A local takes the type of the call it is initialized with, and a loop that reads it stays typed.
    [Fact]
    public void Local_FromACall_KeepsItsTypeInALoop()
    {
        Assert.Equal(3, Call("sumToLimit"));
        Assert.Equal(3, Call("limitedSteps"));
    }
}