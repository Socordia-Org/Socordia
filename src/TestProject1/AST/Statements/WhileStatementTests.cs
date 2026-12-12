using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace TestProject1.AST.Statements;

[TestClass]
public class WhileStatementTests : ParserTestBase
{
    [TestMethod]
    public void While_With_If_Should_Pass()
    {
        var src = "func test() { while a < b && c { if !d { 42; } else { 1; } } }";
        var result = ParseAndGetNodesInFunction(src);

        Assert.AreEqual(0, result.errors.Count);
    }
}