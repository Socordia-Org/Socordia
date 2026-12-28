using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

namespace TestProject1.AST.Expressions;

[TestClass]
public class TupleTests : ParserTestBase
{
    [TestMethod]
    public void SimpleTuple_Should_Pass()
    {
        var src = "func test() { (1, 2); }";
        var result = ParseAndGetNodesInFunction(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    [TestMethod]
    public void TrailingComma_Should_Fail()
    {
        var src = "func test() { (1,2,); }";
        var result = ParseAndGetNodesInFunction(src);

        Assert.AreEqual(1, result.errors.Count);
    }

    [TestMethod]
    public void NamedElements_Should_KeepTheirNames()
    {
        var tuple = FindTupleLiteral("func test() { (x: 1, y: 2); }");

        CollectionAssert.AreEqual(new List<string?> { "x", "y" }, tuple.ElementNames);
        Assert.AreEqual(2, tuple.Elements.Count());
    }

    [TestMethod]
    public void MixedNamedAndPositionalElements_Should_Pass()
    {
        var tuple = FindTupleLiteral("func test() { (x: 1, 2); }");

        CollectionAssert.AreEqual(new List<string?> { "x", null }, tuple.ElementNames);
    }

    [TestMethod]
    public void DuplicateElementName_Should_Fail()
    {
        var result = ParseAndGetNodesInFunction("func test() { (x: 1, x: 2); }");

        Assert.AreEqual(1, result.errors.Count);
    }

    [TestMethod]
    public void NamedTupleType_Should_KeepItsNames()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() -> (x: i32, y: i32) { }");

        Assert.AreEqual(0, errors.Count);

        var tuple = (TupleTypeName)((FunctionDefinition)node).Signature.ReturnType;
        CollectionAssert.AreEqual(new List<string?> { "x", "y" }, tuple.ElementNames);
        Assert.AreEqual(2, tuple.Elements.Count());
    }

    [TestMethod]
    public void MixedNamedAndPositionalTupleType_Should_Pass()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() -> (x: i32, bool) { }");

        Assert.AreEqual(0, errors.Count);

        var tuple = (TupleTypeName)((FunctionDefinition)node).Signature.ReturnType;
        CollectionAssert.AreEqual(new List<string?> { "x", null }, tuple.ElementNames);
    }

    [TestMethod]
    public void DuplicateNamedTupleType_Should_Fail()
    {
        var (_, errors) = ParseAndGetNodesInFunction("func test() -> (x: i32, x: i32) { }");

        Assert.AreEqual(1, errors.Count);
    }

    [TestMethod]
    public void PositionalTupleType_Should_KeepNoNames()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() -> (i32, i32) { }");

        Assert.AreEqual(0, errors.Count);

        var tuple = (TupleTypeName)((FunctionDefinition)node).Signature.ReturnType;
        Assert.IsTrue(tuple.ElementNames.All(name => name is null));
    }

    private static TupleLiteral FindTupleLiteral(string src)
    {
        var unit = CompilationUnit.FromText(src);
        return AstTraversal.Descendants(unit.Declarations).OfType<TupleLiteral>().Single();
    }
}