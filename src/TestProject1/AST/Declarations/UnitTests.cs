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
}