using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// The `memoize` macro accepts generic types as the parameter and result type of the function it is placed in.
public class MemoizeTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "memoize-generic.scs"),
            null, null, "MemoizeTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object? Call(string name, params object?[] arguments) =>
        Named("Globals").GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments);

    [Fact]
    public void Memoize_WithGenericResultType_ReturnsTheCachedValue()
    {
        var first = Call("names", "memoized");
        var second = Call("names", "memoized");

        Assert.IsType<List<string>>(first);
        Assert.Same(first, second);
        Assert.Equal(["memoized"], (List<string>)first!);
    }

    [Fact]
    public void Memoize_WithGenericParameterType_Runs()
    {
        Assert.Equal(2, Call("countWords", new List<string> { "a", "b" }));
    }
}
