using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `a <-> b;` exchanges two assignable places. A variable and a field are swapped and read back at run time.
public class SwapOperatorTests
{
    private static readonly string Mixin =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "Deconstruct.scs");

    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "swap.scs"),
            Mixin
        ], "--root-namespace", "SwapOperatorTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    // The values are exchanged: 1, 2 become 2, 1, which reads as 21.
    [Fact]
    public void Swap_OfTwoVariables_ExchangesTheValues()
    {
        Assert.Equal(21, Call("swapVariables"));
    }

    // The fields of a struct are exchanged too: 3, 4 become 4, 3, which reads as 43.
    [Fact]
    public void Swap_OfTwoFields_ExchangesTheValues()
    {
        Assert.Equal(43, Call("swapFields"));
    }
}
