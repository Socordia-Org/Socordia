using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace TestProject1.AST.Declarations;

[TestClass]
public class UnitTests : ParserTestBase
{
    [TestMethod]
    public void Declaration_Should_Pass()
    {
        var (node, errors) = ParseAndGetNode("unit liter of f64;");

        Assert.AreEqual(0, errors.Count);
        Assert.IsInstanceOfType<UnitDeclaration>(node);
        Assert.AreEqual("liter", ((UnitDeclaration)node).Name);
    }

    [TestMethod]
    public void CompositeUnit_Division_Type_And_Literal_Use_Same_Name()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let x : unit km/h = 12<km/h>; }");

        Assert.AreEqual(0, errors.Count);
        var function = (FunctionDefinition)node;
        var variable = (VariableStatement)function.Body!.Children.First;

        var typeName = (UnitTypeName)variable.Type!;
        Assert.AreEqual("Km_Per_H", typeName.Unit.Name);

        var literal = (UnitLiteral)variable.Initializer;
        Assert.AreEqual("Km_Per_H", literal.Unit);
    }

    // `prefixed` switches the prefix automation on for the group. It is a contextual word after the list, so it can
    // still be used as an ordinary name elsewhere.
    [TestMethod]
    public void Group_WithPrefixed_IsMarked()
    {
        var (node, errors) = ParseAndGetNode("unit_group power of f64 { W; kW; } prefixed");

        Assert.AreEqual(0, errors.Count);
        var group = (UnitGroupDeclaration)node;
        Assert.IsTrue(group.Prefixed);
        CollectionAssert.AreEqual(new List<string> { "W", "kW" }, group.Units);
    }

    [TestMethod]
    public void Group_WithoutPrefixed_IsNotPrefixed()
    {
        var (node, errors) = ParseAndGetNode("unit_group luminosity of f64 { cd; }");

        Assert.AreEqual(0, errors.Count);
        Assert.IsFalse(((UnitGroupDeclaration)node).Prefixed);
    }

    // The written unit keeps the case of its prefix: the canonical name Pascal-cases it, so `mW` and `MW` would be one
    // name, and the prefix automation needs the written form.
    [TestMethod]
    public void UnitLiteral_KeepsTheWrittenName()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let x = 1<mW>; }");

        Assert.AreEqual(0, errors.Count);
        var variable = (VariableStatement)((FunctionDefinition)node).Body!.Children.First;
        var literal = (UnitLiteral)variable.Initializer;

        Assert.AreEqual("MW", literal.Unit);
        Assert.AreEqual("mW", literal.WrittenUnit);
    }

    // A product of one unit with itself is that unit squared: `m*m` is named like `m²`, and the written form keeps the
    // operators so the compiler can tell a product from a declared unit.
    [TestMethod]
    public void CompositeUnit_Multiplication_FoldsThePower()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let a : unit m*m = 12<m*m>; let b = 1<m*m*m>; }");

        Assert.AreEqual(0, errors.Count);
        var function = (FunctionDefinition)node;
        var first = (VariableStatement)function.Body!.Children.First;

        Assert.AreEqual("M2", ((UnitTypeName)first.Type!).Unit.Name);
        Assert.AreEqual("m*m", ((UnitTypeName)first.Type!).WrittenUnit);
        Assert.AreEqual("M2", ((UnitLiteral)first.Initializer).Unit);

        var second = (VariableStatement)function.Body!.Children.Skip(1).First();
        Assert.AreEqual("M3", ((UnitLiteral)second.Initializer).Unit);
    }
}