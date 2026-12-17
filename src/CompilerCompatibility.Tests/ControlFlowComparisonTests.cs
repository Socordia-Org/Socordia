using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Behaviour of the control-flow methods: `Max` (an `if`) and `Sum` (a `while` loop) must return the same values in the
// C# reference and in the Socordia version of the same declarations. The results are compared, not the instructions,
// because the two compilers express a branch or a loop with different instructions.
public class ControlFlowComparisonTests
{
    private static readonly Lazy<Assembly> CSharp = new(() =>
        Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "CSharpSource.dll")));

    private static readonly Lazy<Assembly> Socordia = new(() =>
        Assembly.LoadFrom(CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "metadata-source.scs"), "SocordiaSource")));

    private static object NewSource(Assembly assembly) =>
        Activator.CreateInstance(assembly.GetType("CSharpSource.Source")
            ?? assembly.GetTypes().Single(type => type.Name == "Source"))!;

    private static object? Call(Assembly assembly, string method, params object[] args)
    {
        var type = assembly.GetType("CSharpSource.Source")
            ?? assembly.GetTypes().Single(candidate => candidate.Name == "Source");
        var instance = NewSource(assembly);

        return type.GetMethod(method)!.Invoke(instance, args);
    }

    [Theory]
    [InlineData(3, 7)]
    [InlineData(7, 3)]
    [InlineData(5, 5)]
    [InlineData(-4, -9)]
    [InlineData(0, -1)]
    public void MaxReturnsTheSameValueAsTheCSharpReference(int a, int b)
    {
        Assert.Equal(Call(CSharp.Value, "Max", a, b), Call(Socordia.Value, "Max", a, b));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(10)]
    [InlineData(-3)]
    public void SumReturnsTheSameValueAsTheCSharpReference(int n)
    {
        Assert.Equal(Call(CSharp.Value, "Sum", n), Call(Socordia.Value, "Sum", n));
    }
}
