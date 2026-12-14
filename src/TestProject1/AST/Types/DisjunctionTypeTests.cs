using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace TestProject1.AST.Types;

[TestClass]
public class DisjunctionTypeTests : ParserTestBase
{
    [TestMethod]
    public void ReturnType_OfTwoMembers_IsADisjunction()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() -> string | int { }");

        Assert.AreEqual(0, errors.Count);

        var disjunction = (DisjunctionTypeName)((FunctionDefinition)node).Signature.ReturnType;
        Assert.AreEqual(2, disjunction.Members.Count());
    }

    [TestMethod]
    public void VariableType_OfTwoMembers_IsADisjunction()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let x: string | int = 1; }");

        Assert.AreEqual(0, errors.Count);

        var statement = (VariableStatement)((FunctionDefinition)node).Body!.Children.First;
        Assert.IsInstanceOfType<DisjunctionTypeName>(statement.Type);
    }

    // In an expression `|` stays the bitwise operator, so `a | b` is still a binary expression.
    [TestMethod]
    public void BitwiseOr_InAnExpression_IsStillBinary()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let x = a | b; }");

        Assert.AreEqual(0, errors.Count);

        var statement = (VariableStatement)((FunctionDefinition)node).Body!.Children.First;
        Assert.IsInstanceOfType<BinaryOperatorExpression>(statement.Initializer);
    }
}
