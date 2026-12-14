using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// An array literal gives an array whose elements can be read, written and swapped by index.
public class ArrayAccessTests
{
    private static readonly string Mixin =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "Deconstruct.scs");

    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "array.scs"),
            Mixin
        ], "--root-namespace", "ArrayAccessTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void Index_ReadsTheElementAtThePosition()
    {
        Assert.Equal(5, Call("readElement"));
    }

    [Fact]
    public void Index_WritesTheElement()
    {
        // The first element becomes 9, the second stays 2: 9 * 10 + 2.
        Assert.Equal(92, Call("writeElement"));
    }

    [Fact]
    public void Swap_OfTwoElements_ExchangesTheValues()
    {
        // 1, 2 become 2, 1: 2 * 10 + 1.
        Assert.Equal(21, Call("swapElements"));
    }
}
