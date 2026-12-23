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

    [TestMethod]
    public void ParameterType_OfTwoMembers_IsADisjunction()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test(value: string | int) { }");

        Assert.AreEqual(0, errors.Count);

        var parameter = ((FunctionDefinition)node).Signature.Parameters.Single();
        Assert.IsInstanceOfType<DisjunctionTypeName>(parameter.Type);
    }

    [TestMethod]
    public void ParamsElementType_OfTwoMembers_IsADisjunction()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test(...values: string | int) { }");

        Assert.AreEqual(0, errors.Count);

        var parameter = ((FunctionDefinition)node).Signature.Parameters.Single();
        var array = (ArrayTypeName)parameter.Type;
        Assert.IsInstanceOfType<DisjunctionTypeName>(array.ElementType);
    }

    [TestMethod]
    public void GenericTypeArgument_OfTwoMembers_IsADisjunction()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let x: Box<string | int> = 1; }");

        Assert.AreEqual(0, errors.Count);

        var statement = (VariableStatement)((FunctionDefinition)node).Body!.Children.First;
        var generic = (GenericTypeName)statement.Type;
        Assert.IsInstanceOfType<DisjunctionTypeName>(generic.GenericArguments.Single());
    }

    [TestMethod]
    public void GenericCallTypeArgument_OfTwoMembers_IsADisjunction()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let x = identity<string | int>(1); }");

        Assert.AreEqual(0, errors.Count);

        var statement = (VariableStatement)((FunctionDefinition)node).Body!.Children.First;
        var call = (CallExpression)statement.Initializer;
        Assert.IsInstanceOfType<DisjunctionTypeName>(call.TypeArguments.Single());
    }

    [TestMethod]
    public void ParenthesizedDisjunction_KeepsItsNesting()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() -> (string | int) | bool { }");

        Assert.AreEqual(0, errors.Count);

        var disjunction = (DisjunctionTypeName)((FunctionDefinition)node).Signature.ReturnType;
        Assert.AreEqual(2, disjunction.Members.Count());
        Assert.IsInstanceOfType<DisjunctionTypeName>(disjunction.Members.First());
        Assert.AreEqual("(string | int) | bool", disjunction.ToString());
    }

    [TestMethod]
    public void SingleParenthesizedType_IsNotATuple()
    {
        var (node, errors) = ParseAndGetNodesInFunction("func test() { let x: (string | int)[] = 1; }");

        Assert.AreEqual(0, errors.Count);

        var statement = (VariableStatement)((FunctionDefinition)node).Body!.Children.First;
        var array = (ArrayTypeName)statement.Type;
        Assert.IsInstanceOfType<DisjunctionTypeName>(array.ElementType);
    }
}
