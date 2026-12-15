using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Generic methods of the .NET runtime can be called with explicit type arguments or with type arguments inferred from
// the arguments, such as System.HashCode.Combine<T1, T2> and System.Array.Empty<T>.
public class GenericBclMethodTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-bcl-methods.scs"),
            null, null, "GenericBclMethodTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void HashCodeCombine_WorksExplicitlyAndInferred()
    {
        Assert.Equal(System.HashCode.Combine(1, 2), Call("hashCodeCombineExplicit"));
        Assert.Equal(System.HashCode.Combine(1, 2), Call("hashCodeCombineInferred"));
    }

    [Fact]
    public void HashCodeCombine_InfersReferenceTypeArguments()
    {
        Assert.Equal(System.HashCode.Combine("first", "second"), Call("hashCodeCombineStrings"));
    }

    [Fact]
    public void ArrayEmpty_WorksWithExplicitTypeArguments()
    {
        Assert.Equal(0, Call("arrayEmptyExplicit"));
        Assert.Equal(0, Call("arrayEmptyStrings"));
    }
}
