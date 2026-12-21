using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;

namespace TestProject1.AST.Expressions;

[TestClass]
public class SpreadParserTests : ParserTestBase
{
    private static CollectionExpression ParseInitializer(string source)
    {
        var (node, errors) = ParseAndGetNodesInFunction(source);

        Assert.AreEqual(0, errors.Count);
        var function = (FunctionDefinition)node;
        var variable = (VariableStatement)function.Body!.Children.First;

        return (CollectionExpression)variable.Initializer;
    }

    [TestMethod]
    public void Spread_Should_ParseAsSpreadEntry()
    {
        var collection = ParseInitializer("func test() { let values = [..source]; }");

        var spread = (SpreadExpression)AssertSingle(collection.Elements);
        Assert.IsInstanceOfType<Identifier>(spread.Source);
    }

    [TestMethod]
    public void Range_InLiteral_Should_StayRange()
    {
        var collection = ParseInitializer("func test() { let values = [1..4, 5]; }");

        var first = collection.Elements.First();
        Assert.IsInstanceOfType<BinaryOperatorExpression>(first);
        Assert.AreEqual("..", ((BinaryOperatorExpression)first).Operator);
        Assert.AreEqual(2, collection.Elements.Count());
    }

    [TestMethod]
    public void Spread_OfParenthesizedRange_Should_ParseAsSpread()
    {
        var collection = ParseInitializer("func test() { let values = [..(1..4)]; }");

        var spread = (SpreadExpression)AssertSingle(collection.Elements);
        Assert.IsInstanceOfType<BinaryOperatorExpression>(spread.Source);
    }

    [TestMethod]
    public void Spread_AfterValue_Should_ParseAsSpread()
    {
        var collection = ParseInitializer("func test() { let values = [0, ..source, 1]; }");

        Assert.AreEqual(3, collection.Elements.Count());
        Assert.IsInstanceOfType<SpreadExpression>(collection.Elements.ElementAt(1));
    }

    [TestMethod]
    public void Spread_WithoutSource_Should_Fail()
    {
        var (_, errors) = ParseAndGetNodesInFunction("func test() { let values = [..]; }");

        Assert.AreEqual(1, errors.Count);
    }

    [TestMethod]
    public void Spread_WithTrailingComma_Should_Fail()
    {
        var (_, errors) = ParseAndGetNodesInFunction("func test() { let values = [..source,]; }");

        Assert.AreEqual(1, errors.Count);
    }

    [TestMethod]
    public void Spread_IncompleteInput_Should_EndTheParse()
    {
        var (_, errors) = ParseAndGetNodesInFunction("func test() { let values = [..");

        Assert.IsTrue(errors.Count > 0);
    }

    private static T AssertSingle<T>(IEnumerable<T> values)
    {
        var list = values.ToList();
        Assert.AreEqual(1, list.Count);
        return list[0];
    }
}
