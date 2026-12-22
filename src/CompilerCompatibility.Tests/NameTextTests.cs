using Socordia.CodeAnalysis.AST;
using Xunit;

namespace CompilerCompatibility.Tests;

public class NameTextTests
{
    [Fact]
    public void SplitTypeArguments_TrimsArgumentsAndKeepsNestedGenericsTogether()
    {
        Assert.Equal(["i32", "string"],
            NameText.SplitTypeArguments("i32, string"));
        Assert.Equal(["Dictionary<string, List<i32>>", "bool"],
            NameText.SplitTypeArguments(" Dictionary<string, List<i32>> , bool "));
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
