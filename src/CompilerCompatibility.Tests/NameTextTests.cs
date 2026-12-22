using Socordia.CodeAnalysis.AST;
using Xunit;

namespace CompilerCompatibility.Tests;

public class NameTextTests
{
    [Theory]
    [InlineData(null, "Name", "Name")]
    [InlineData("", "Name", "Name")]
    [InlineData("Ns", "Name", "Ns.Name")]
    public void Qualify_JoinsTheNamespaceOnlyWhenItIsNotEmpty(string? @namespace, string name, string expected)
    {
        Assert.Equal(expected, NameText.Qualify(@namespace, name));
    }

    [Theory]
    [InlineData("Name", "Name", null)]
    [InlineData("Ns.Name", "Name", "Ns")]
    [InlineData("A.B.Name", "Name", "A.B")]
    public void SplitLastSegment_SplitsAtTheLastDot(string name, string expectedLast, string? expectedPrefix)
    {
        Assert.Equal((expectedLast, expectedPrefix), NameText.SplitLastSegment(name));
    }

    [Theory]
    [InlineData("Box`2", "Box")]
    [InlineData("Box", "Box")]
    public void StripArity_RemovesTheMetadataTypeParameterSuffix(string name, string expected)
    {
        Assert.Equal(expected, NameText.StripArity(name));
    }

    [Theory]
    [InlineData("i32[]", "i32")]
    [InlineData("List<i32>[]", "List<i32>")]
    [InlineData("(i32, string)[]", null)]
    [InlineData("i32", null)]
    public void ArrayElementType_ReturnsTheElementOnlyForASingleArrayType(string typeName, string? expected)
    {
        Assert.Equal(expected, NameText.ArrayElementType(typeName));
    }

    [Fact]
    public void TryGetTypeArguments_RequiresAngleBracketsAroundTheArguments()
    {
        Assert.True(NameText.TryGetTypeArguments("Dictionary<Ns.Key, List<i32>>", out var arguments));
        Assert.Equal(["Ns.Key", "List<i32>"], arguments);
        Assert.False(NameText.TryGetTypeArguments("List", out _));
        Assert.False(NameText.TryGetTypeArguments("List<i32", out _));
    }

    [Fact]
    public void SplitTypeArguments_TrimsArgumentsAndKeepsNestedGenericsTogether()
    {
        Assert.Equal(["i32", "string"],
            NameText.SplitTypeArguments("i32, string"));
        Assert.Equal(["Dictionary<string, List<i32>>", "bool"],
            NameText.SplitTypeArguments(" Dictionary<string, List<i32>> , bool "));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    [InlineData("Box", "Box")]
    [InlineData("Ns.Box<i32>", "Box")]
    [InlineData("Global::Ns.Box<T>", "Box")]
    [InlineData(" Box <i32> ", "Box")]
    public void SimpleTypeName_ReturnsTheUnqualifiedNameWithoutArguments(string? typeName, string expected)
    {
        Assert.Equal(expected, NameText.SimpleTypeName(typeName));
    }

    [Theory]
    [InlineData("name", true)]
    [InlineData("_private", true)]
    [InlineData("", false)]
    [InlineData("1name", false)]
    [InlineData("a.b", false)]
    [InlineData("a-b", false)]
    public void IsSimpleIdentifier_AcceptsLettersUnderscoresAndDigitsAfterTheFirstCharacter(
        string text, bool expected)
    {
        Assert.Equal(expected, NameText.IsSimpleIdentifier(text));
    }
}
