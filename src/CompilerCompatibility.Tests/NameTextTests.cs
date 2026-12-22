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
}
