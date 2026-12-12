using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace TestProject1.AST.Statements;

[TestClass]
public class VariableTests : ParserTestBase
{
    [TestMethod]
    public void VariableDeclaration_Full_MissMatch_Types_Should_Pass()
    {
        var (node, errors) = ParseAndGetNodesInFunction("let hello : bool = \"true\";");

        Assert.AreEqual(0, errors.Count);
        var variable = (VariableStatement)node;
        Assert.AreEqual("hello", variable.Name);
        Assert.IsFalse(variable.IsMutable);
    }

    [TestMethod]
    public void VariableDeclaration_Mutable_Full_BoolValue_Should_Pass()
    {
        var (node, errors) = ParseAndGetNodesInFunction("let mut hello : bool = true;");

        Assert.AreEqual(0, errors.Count);
        var variable = (VariableStatement)node;
        Assert.AreEqual("hello", variable.Name);
        Assert.IsTrue(variable.IsMutable);
    }

    [TestMethod]
    public void VariableDeclaration_Without_Type_Should_Pass()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let hello = 42; }");

        Assert.AreEqual(0, errors.Count);
        var variable = (VariableStatement)((FunctionDefinition)node).Body!.Children.First;
        Assert.AreEqual("hello", variable.Name);
        Assert.IsInstanceOfType<NoTypeName>(variable.Type);
    }
}