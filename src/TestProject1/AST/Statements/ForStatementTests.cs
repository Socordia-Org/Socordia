using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace TestProject1.AST.Statements;

[TestClass]
public class ForStatementTests : ParserTestBase
{
    [TestMethod]
    public void For_With_If_Should_Pass()
    {
        var src = "func test() { for x in 1..5 { if !d { 42; } else { 1; } } }";
        var result = ParseAndGetNodesInFunction(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    [TestMethod]
    public void For_With_Type_In_Array_With_If_Should_Pass()
    {
        var src = "func test() { for x : i32 in arr { if !d { 42; } else { 1; } } }";
        var result = ParseAndGetNodesInFunction(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    [TestMethod]
    public void For_With_Type_With_If_Should_Pass()
    {
        var src = "func test() { for x : i32 in 1..5 { if !d { 42; } else { 1; } } }";
        var result = ParseAndGetNodesInFunction(src);

        Assert.AreEqual(0, result.errors.Count);
    }
}