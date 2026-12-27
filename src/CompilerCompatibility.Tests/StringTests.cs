using System.Collections.Immutable;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A string is a runtime type, so its members are reached like those of any other value, and `+` joins it with a value
// of any type by asking that value for its text.
public class StringTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "strings.scs"))));

    private static object? Call(string name, params object[] arguments) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, arguments);

    [Fact]
    public void Length_OfAString_IsItsCharacterCount() => Assert.Equal(5, Call("lengthOfText"));

    [Fact]
    public void MemberOfAString_IsReachedLikeThatOfAnyValue() => Assert.Equal("HALLO", Call("upperOf"));

    [Fact]
    public void ToString_OfAValue_IsItsText() => Assert.Equal("42", Call("textOfNumber"));

    [Fact]
    public void PlusWithANumber_JoinsItsText() => Assert.Equal("v=42", Call("concatNumber"));

    [Fact]
    public void PlusWithAString_JoinsTheTwo() => Assert.Equal("v=abc", Call("concatText"));

    // The joined text is a string itself, so its members are reached on the result of the expression.
    [Fact]
    public void Plus_YieldsAString_WithItsOwnMembers() => Assert.Equal(3, Call("concatThenLength"));

    // A join runs left to right, so each further value is added to the text built so far.
    [Fact]
    public void Plus_JoinsLeftToRight() => Assert.Equal("a1b", Call("concatBothSides"));

    // An array keeps its own `Length`, which counts the elements instead of characters.
    [Fact]
    public void Length_OfAnArray_IsItsElementCount() => Assert.Equal(3, Call("lengthOfArray", ImmutableArray.Create(1, 2, 3)));
}
