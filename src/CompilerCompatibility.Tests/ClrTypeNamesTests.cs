using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Macros;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ClrTypeNamesTests
{
    [Theory]
    [InlineData("System.Int32", "i32")]
    [InlineData("Int32", "i32")]
    [InlineData("System.Decimal", "decimal")]
    [InlineData("object", "obj")]
    [InlineData("System.Half", "f16")]
    public void TryGetSocordiaName_MapsClrSpellingsToKeywords(string clrName, string expected)
    {
        Assert.True(ClrTypeNames.TryGetSocordiaName(clrName, out var name));
        Assert.Equal(expected, name);
    }

    [Fact]
    public void TryGetSocordiaName_RejectsCustomTypes() =>
        Assert.False(ClrTypeNames.TryGetSocordiaName("Custom", out _));

    [Theory]
    [InlineData("Int32[]", "i32[]", true)]
    [InlineData("System.Decimal", "decimal", true)]
    [InlineData("String", "bool", false)]
    public void CompileTimeEvaluator_ComparesTypeNamesInEitherSpelling(string a, string b, bool expected) =>
        Assert.Equal(expected, CompileTimeEvaluator.SameType(a, b));
}
