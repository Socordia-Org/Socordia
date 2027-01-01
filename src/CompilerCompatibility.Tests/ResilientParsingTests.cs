using Xunit;

namespace CompilerCompatibility.Tests;

public class ResilientParsingTests
{
    [Theory]
    [InlineData("mixin Visitor<..TNode> for interface { $types { func Visit(node: $value); } }")]
    [InlineData("mixin V<..T> for interface { }")]
    [InlineData("mixin V<1> for interface { func f(); }")]
    [InlineData("mixin V< for class { func f() { } }")]
    public void BrokenTypeParameters_AreReportedAndDoNotHang(string mixin)
    {
        var messages = ResilientParsingHarness.Run(mixin + "\nfunc main() { }");

        Assert.Contains(messages, message => message.StartsWith("Expected a type parameter name"));
    }
}
