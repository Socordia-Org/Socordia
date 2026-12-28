using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A generic union holds one of its cases, and `is` on the union tells which case it holds.
public class GenericUnionCaseTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "generic-union-case.scs"),
            null, null, "GenericUnionCaseTestOut")));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void PayloadCase_IsTheHeldCase()
    {
        Assert.Equal(true, Call("holdsPayload"));
    }

    [Fact]
    public void EmptyCase_IsTheHeldCase()
    {
        Assert.Equal(true, Call("holdsEmpty"));
    }
}
