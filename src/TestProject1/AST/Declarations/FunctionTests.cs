using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace TestProject1.AST.Declarations;

[TestClass]
public class FunctionTests : ParserTestBase
{
    [TestMethod]
    public void FunctionDeclaration_With_Multiple_Parameters_And_Default_Value_Should_Pass()
    {
        var src = "func test(something : i32, hello : bool = true) -> i32 { 123; }";
        var result = ParseAndGetNode(src);
        var function = (FunctionDefinition)result.nodes;

        Assert.AreEqual(0, result.errors.Count);

        Assert.AreEqual("i32", ((SimpleTypeName)function.Signature.ReturnType!).Name);
        Assert.AreEqual("test", function.Signature.Name.Name);

        var prms = function.Signature.Parameters.ToList();
        Assert.AreEqual(2, prms.Count);
        Assert.AreEqual("something", prms[0].Name);
        Assert.AreEqual("hello", prms[1].Name);
    }

    [TestMethod]
    public void FunctionDeclaration_With_Multiple_Parameters_And_Trailing_Comma_Should_Fail()
    {
        var src = "func test(something : i32, hello : bool,) -> i32 { 123; }";
        var result = ParseAndGetNode(src);

        Assert.AreEqual(1, result.errors.Count);
    }

    [TestMethod]
    public void FunctionDeclaration_With_Multiple_Parameters_Should_Pass()
    {
        var src = "func test(something : i32, hello : bool) -> i32 { 123; }";
        var result = ParseAndGetNode(src);
        var function = (FunctionDefinition)result.nodes;

        Assert.AreEqual(0, result.errors.Count);

        Assert.AreEqual("i32", ((SimpleTypeName)function.Signature.ReturnType!).Name);
        Assert.AreEqual("test", function.Signature.Name.Name);

        var prms = function.Signature.Parameters.ToList();
        Assert.AreEqual("something", prms[0].Name);
        Assert.AreEqual("hello", prms[1].Name);
    }

    [TestMethod]
    public void FunctionDeclaration_With_Parameter_And_Default_Value_Should_Pass()
    {
        var src = "func test(something : i32 = 42) -> i32 { 123; }";
        var result = ParseAndGetNode(src);
        var function = (FunctionDefinition)result.nodes;

        Assert.AreEqual(0, result.errors.Count);

        Assert.AreEqual("test", function.Signature.Name.Name);

        var prm = function.Signature.Parameters.Single();
        Assert.AreEqual("something", prm.Name);
        Assert.AreEqual(42, ((LiteralNode)prm.DefaultValue!).Value);
    }

    [TestMethod]
    public void FunctionDeclaration_With_Parameter_Should_Pass()
    {
        var src = "func test(something : i32) -> i32 { 123; }";
        var result = ParseAndGetNode(src);
        var function = (FunctionDefinition)result.nodes;

        Assert.AreEqual(0, result.errors.Count);

        Assert.AreEqual("i32", ((SimpleTypeName)function.Signature.ReturnType!).Name);
        Assert.AreEqual("test", function.Signature.Name.Name);
        Assert.AreEqual("something", function.Signature.Parameters.Single().Name);
    }

    [TestMethod]
    public void FunctionDeclaration_Without_Parameters_Should_Pass()
    {
        var src = "func test() -> i32 { 123; }";
        var result = ParseAndGetNode(src);
        var function = (FunctionDefinition)result.nodes;

        Assert.AreEqual(0, result.errors.Count);

        Assert.AreEqual("i32", ((SimpleTypeName)function.Signature.ReturnType!).Name);
        Assert.AreEqual("test", function.Signature.Name.Name);
        Assert.AreEqual(0, function.Signature.Parameters.Count());
    }

    [TestMethod]
    public void FunctionDeclaration_With_Modifiers_Should_Pass()
    {
        var src = "public static func test() -> i32 { 123; }";
        var result = ParseAndGetNode(src);
        var function = (FunctionDefinition)result.nodes;

        Assert.AreEqual(0, result.errors.Count);

        Assert.IsTrue(function.Modifiers.Contains(Modifier.Public));
        Assert.IsTrue(function.Modifiers.Contains(Modifier.Static));
        Assert.AreEqual("test", function.Signature.Name.Name);
    }

    [TestMethod]
    public void FunctionDeclaration_With_Modifiers_With_Trailling_Comma_Should_Fail()
    {
        var src = "public static func test(hello : i32,) -> i32 { 123; }";
        var result = ParseAndGetNode(src);

        Assert.AreEqual(1, result.errors.Count);
    }

    // `...values: i32` names the array the extra arguments are collected in; `...i32` leaves it unnamed.
    [TestMethod]
    public void FunctionDeclaration_With_Params_Parameter_Should_Pass()
    {
        var src = "func test(something : i32, ...values : i32) -> i32 { 123; }";
        var result = ParseAndGetNode(src);
        var function = (FunctionDefinition)result.nodes;
        var parameters = function.Signature.Parameters.ToList();

        Assert.AreEqual(0, result.errors.Count);
        Assert.IsFalse(parameters[0].IsParams);
        Assert.IsTrue(parameters[1].IsParams);
        Assert.AreEqual("values", parameters[1].Name);
        Assert.AreEqual(1, ((ArrayTypeName)parameters[1].Type).Dimensions);
        Assert.AreEqual("i32", ((SimpleTypeName)((ArrayTypeName)parameters[1].Type).ElementType).Name);
    }

    [TestMethod]
    public void FunctionDeclaration_With_Unnamed_Params_Parameter_Should_Pass()
    {
        var src = "func test(...i32) -> i32 { 123; }";
        var result = ParseAndGetNode(src);
        var function = (FunctionDefinition)result.nodes;

        Assert.AreEqual(0, result.errors.Count);
        Assert.IsTrue(function.Signature.Parameters.Single().IsParams);
    }

    // The params parameter takes the trailing arguments, so nothing may follow it.
    [TestMethod]
    public void FunctionDeclaration_With_Params_Parameter_Not_Last_Should_Fail()
    {
        var src = "func test(...values : i32, something : i32) -> i32 { 123; }";
        var result = ParseAndGetNode(src);

        Assert.AreNotEqual(0, result.errors.Count);
    }

    // A mixin writes a `$fields` marker where its parameters go. The marker is expanded before a consumer reads the
    // mixin, so the declaration only has to stay parseable.
    [TestMethod]
    public void FunctionDeclaration_With_Fields_Placeholder_In_Parameter_List_Should_Pass()
    {
        var src = "func test($fields(\", \") { out __$field: $fieldType }) -> i32 { 123; }";
        var result = ParseAndGetNode(src);
        var function = (FunctionDefinition)result.nodes;

        Assert.AreEqual(0, result.errors.Count);
        Assert.AreEqual(0, function.Signature.Parameters.Count());
    }
}