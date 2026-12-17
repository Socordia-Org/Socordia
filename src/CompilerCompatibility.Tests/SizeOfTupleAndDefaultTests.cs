using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `sizeof` gives the size of an unmanaged type as an i32, a tuple expression builds a ValueTuple, and `default(T)` calls
// the operator a type overloads.
public class SizeOfTupleAndDefaultTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "sizeof-and-tuples.scs"),
            null, null, "SizeOfTupleTestOut")));

    private static readonly Lazy<Assembly> Money = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "default-operator.scs"),
            null, null, "DefaultOperatorTestOut")));

    private static object? Call(Assembly assembly, string name) =>
        assembly.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    // sizeof(i32) is 4 and the struct of an i32 and an i64 is 16 bytes with its padding, so the sum is 20.
    [Fact]
    public void SizeOf_GivesTheSizeOfTheUnmanagedTypes()
    {
        Assert.Equal(20, Call(Compiled.Value, "sizes"));
    }

    // A tuple expression is a ValueTuple holding its elements in order.
    [Fact]
    public void TupleExpression_BuildsAValueTupleWithItsElements()
    {
        var tuple = Call(Compiled.Value, "pair");

        Assert.Equal("System.ValueTuple`2", tuple!.GetType().GetGenericTypeDefinition().FullName);
        Assert.Equal(42, tuple.GetType().GetField("Item1")!.GetValue(tuple));
        Assert.Equal(true, tuple.GetType().GetField("Item2")!.GetValue(tuple));
    }

    // `default(Money)` runs the operator Money declares, not the zero value.
    [Fact]
    public void DefaultOperator_IsCalledWhenOverloaded()
    {
        Assert.Equal(7, Call(Money.Value, "probe"));
    }

    [Fact]
    public void SizeOf_OfAManagedType_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "sizeof-managed.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("sizeof needs an unmanaged type, but 'string' is managed", ex.Message, StringComparison.Ordinal);
    }
}

