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
        CompilerRunner.ProgramGlobals(Compiled.Value)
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

    private static readonly Lazy<Assembly> FromEnd = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "array-from-end.scs")],
            "--root-namespace", "ArrayFromEndOut")));

    private static object? CallFromEnd(string name) =>
        CompilerRunner.ProgramGlobals(FromEnd.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void FromEnd_ReadsTheLastElement()
    {
        Assert.Equal(6, CallFromEnd("lastElement"));
    }

    [Fact]
    public void FromEnd_ReadsTheElementCountedFromTheEnd()
    {
        Assert.Equal(5, CallFromEnd("secondToLastElement"));
    }

    private static readonly Lazy<Assembly> RangeSlice = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "array-range-slice.scs")],
            "--root-namespace", "ArrayRangeSliceOut")));

    private static object? CallRangeSlice(string name) =>
        CompilerRunner.ProgramGlobals(RangeSlice.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void RangeSlice_FromEndBound_LeavesOutTheFirstAndLastElement()
    {
        Assert.Equal(2, CallRangeSlice("middleLength"));
        Assert.Equal(5, CallRangeSlice("middleFirst"));
    }

    [Fact]
    public void RangeSlice_ExclusiveEnd_StopsBeforeTheBound()
    {
        Assert.Equal(2, CallRangeSlice("exclusiveLength"));
    }

    [Fact]
    public void RangeSlice_StartAfterEnd_Throws()
    {
        var ex = Assert.Throws<TargetInvocationException>(() => CallRangeSlice("backwardsLength"));
        Assert.IsType<IndexOutOfRangeException>(ex.InnerException);
    }

    [Fact]
    public void RangeSlice_EndPastTheLength_Throws()
    {
        var ex = Assert.Throws<TargetInvocationException>(() => CallRangeSlice("endPastLength"));
        Assert.IsType<IndexOutOfRangeException>(ex.InnerException);
    }

    [Fact]
    public void RangeSlice_EmptyRange_HasNoElements()
    {
        Assert.Equal(0, CallRangeSlice("emptyInclusiveLength"));
        Assert.Equal(0, CallRangeSlice("emptyExclusiveLength"));
    }

    [Fact]
    public void SingleIndex_OutOfRange_ThrowsIndexOutOfRange()
    {
        var ex = Assert.Throws<TargetInvocationException>(() => CallRangeSlice("singleOutOfRange"));
        Assert.IsType<IndexOutOfRangeException>(ex.InnerException);
    }

    [Fact]
    public void RangeSlice_OfAString_ReturnsTheSubstring()
    {
        Assert.Equal("ocordi", CallRangeSlice("stringSlice"));
    }

    private static readonly Lazy<Assembly> StringIndexer = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "string-indexer.scs")],
            "--root-namespace", "StringIndexerOut")));

    private static object? CallStringIndexer(string name) =>
        CompilerRunner.ProgramGlobals(StringIndexer.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void StringIndex_ReadsTheCharAtThePosition()
    {
        Assert.Equal('a', CallStringIndexer("firstChar"));
    }

    [Fact]
    public void StringIndex_FromEnd_ReadsTheLastChar()
    {
        Assert.Equal('c', CallStringIndexer("lastChar"));
    }

    [Fact]
    public void StringIndex_ReadsANonAsciiChar()
    {
        Assert.Equal('é', CallStringIndexer("unicodeChar"));
    }

    [Fact]
    public void StringIndex_OnAnEmptyString_Throws()
    {
        var ex = Assert.Throws<TargetInvocationException>(() => CallStringIndexer("emptyFirst"));
        Assert.IsType<IndexOutOfRangeException>(ex.InnerException);
    }

    [Fact]
    public void FromEnd_WritesTheLastElement()
    {
        // 1, 2, 9: 1 * 100 + 2 * 10 + 9.
        Assert.Equal(129, CallFromEnd("writeFromEnd"));
    }
}

