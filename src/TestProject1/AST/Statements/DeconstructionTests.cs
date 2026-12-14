using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;

namespace TestProject1.AST.Statements;

[TestClass]
public class DeconstructionTests : ParserTestBase
{
    [TestMethod]
    public void Deconstruction_DeclaresEveryName()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let (x, y) = p; }");

        Assert.AreEqual(0, errors.Count);

        var statement = (DeconstructionStatement)((FunctionDefinition)node).Body!.Children.First;

        Assert.AreEqual(2, statement.Names.Count);
        Assert.AreEqual("x", statement.Names[0].Name);
        Assert.AreEqual("y", statement.Names[1].Name);
        Assert.IsFalse(statement.IsMutable);
        Assert.AreEqual("p", ((Identifier)statement.Initializer).Name);
    }

    [TestMethod]
    public void Deconstruction_Mutable_Should_Pass()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let mut (x, y) = p; }");

        Assert.AreEqual(0, errors.Count);

        var statement = (DeconstructionStatement)((FunctionDefinition)node).Body!.Children.First;

        Assert.IsTrue(statement.IsMutable);
    }

    // A single name is what `let x = p;` already declares, so the parentheses are reported instead of being read as a
    // declaration of one name.
    [TestMethod]
    public void Deconstruction_WithOneName_Should_Fail()
    {
        var (_, errors) = ParseAndGetNodesInFunction("func test() { let (x) = p; }");

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0].Text, "at least two names");
    }

    [TestMethod]
    public void Deconstruction_TrailingComma_Should_Fail()
    {
        var (_, errors) = ParseAndGetNodesInFunction("func test() { let (x, y,) = p; }");

        Assert.AreNotEqual(0, errors.Count);
        Assert.IsTrue(errors.Any(error => error.Text.Contains("Trailing comma is forbidden")));
    }

    // The type belongs to the instance, so writing one down would only repeat the initializer.
    [TestMethod]
    public void Deconstruction_WithAType_Should_Fail()
    {
        var (_, errors) = ParseAndGetNodesInFunction("func test() { let (x, y): Point = p; }");

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0].Text, "cannot have a type");
    }

    // A field or a global declares a single name, so the parentheses are reported where they cannot be followed.
    [TestMethod]
    public void DeconstructionOutsideAFunction_Should_Fail()
    {
        var (_, errors) = ParseAndGetNodes("let (x, y) = p;");

        Assert.AreEqual(1, errors.Count);
        StringAssert.Contains(errors[0].Text, "only allowed in a function body");
    }

    // The statement parse point hands a plain `let` to the unchanged parser, so the two forms cannot drift apart.
    [TestMethod]
    public void PlainDeclaration_StillParsesAsAVariable()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let x = 1; }");

        Assert.AreEqual(0, errors.Count);

        var statement = (VariableStatement)((FunctionDefinition)node).Body!.Children.First;

        Assert.AreEqual("x", statement.Name);
    }
}
