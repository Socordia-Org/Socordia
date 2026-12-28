using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Query expressions lower to the Where and Select methods of their source, so each query runs as the LINQ call it names.
public class QueryExecutionTests
{
    [Theory]
    [InlineData("where_select", new[] { 4, 6 })]
    [InlineData("select_only", new[] { 2, 4, 6 })]
    [InlineData("identity", new[] { 1, 2, 3 })]
    [InlineData("typed_select", new[] { 2, 3, 4 })]
    public void Query_OverArray_ReturnsTheSelectedValues(string function, int[] expected)
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(expected, Values(Call(globals, function, ImmutableArray.Create(1, 2, 3))));
    }

    // An IEnumerable<T> source is queried through the same Where and Select, without a buffer.
    [Fact]
    public void Query_OverSequence_ReturnsTheSelectedValues()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 4, 6 }, Values(Call(globals, "sequence_select", new List<int> { 1, 2, 3 })));
    }

    // An ImmutableArray source uses the Where and Select of ImmutableArray's sequence, with the same result.
    [Fact]
    public void Query_OverImmutableArray_ReturnsTheSelectedValues()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 4, 6 }, Values(Call(globals, "immutable_select", ImmutableArray.Create(1, 2, 3))));
    }

    // A let binds a name for the clauses after it: y is x * 10, and select reads both y and x.
    [Fact]
    public void Query_WithLet_ReadsTheBoundNamesInLaterClauses()
    {
        var globals = CompileGlobals("query.scs");

        Assert.Equal(new[] { 22, 33 }, Values(Call(globals, "let_where_select", ImmutableArray.Create(1, 2, 3))));
    }

    // A type with its own Where and Select is queried through those instance methods, not through extension methods.
    [Fact]
    public void Query_OverTypeWithInstanceMethods_CallsThem()
    {
        var globals = CompileGlobals("query.scs");
        var bag = Activator.CreateInstance(globals.Assembly.GetTypes().Single(t => t.Name == "Bag"))!;

        Assert.Same(bag, Call(globals, "over_bag", bag));
    }

    private static int[] Values(object? result) =>
        ((IEnumerable)result!).Cast<int>().ToArray();

    private static object? Call(Type globals, string name, params object[] arguments) =>
        globals.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, arguments);

    private static Type CompileGlobals(string fixture)
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", fixture));
        var asm = Assembly.LoadFrom(dll);
        return asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals");
    }
}
