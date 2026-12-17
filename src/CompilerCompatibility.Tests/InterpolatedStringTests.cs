using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// An interpolated string produces the same text as C# for its literal parts, names, expressions, formats and alignments.
public class InterpolatedStringTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "interpolated-strings.scs"),
            null, null, "InterpolatedStringTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void PlainString_IsUnchanged()
    {
        Assert.Equal("hello", Call("plain"));
    }

    [Fact]
    public void DollarName_ReadsTheName()
    {
        Assert.Equal("hello world", Call("byName"));
    }

    [Fact]
    public void BracedExpression_EvaluatesTheExpression()
    {
        Assert.Equal("sum: 5", Call("expression"));
    }

    [Fact]
    public void Format_UsesTheFormatString()
    {
        Assert.Equal($"pi={3.14159:F2}", Call("format"));
    }

    [Fact]
    public void Alignment_PadsTheValue()
    {
        Assert.Equal("[    42]", Call("alignment"));
    }

    [Fact]
    public void HexFormat_WritesHexadecimal()
    {
        Assert.Equal("2A", Call("hex"));
    }

    [Fact]
    public void ConstantHole_IsFoldedIntoOneText()
    {
        Assert.Equal("value: abc", Call("constantHole"));
    }

    [Fact]
    public void IntegerArithmeticHole_IsFoldedToItsValue()
    {
        Assert.Equal("sum: 3, chain: 9", Call("constantArithmetic"));
    }

    [Fact]
    public void DivisionHole_IsComputedAtRunTime()
    {
        Assert.Equal("half: 5", Call("divisionHole"));
    }

    [Fact]
    public void EscapedDollar_IsADollarSign()
    {
        Assert.Equal("costs $5", Call("escapedDollar"));
    }
}
