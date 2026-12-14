using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST.Declarations;

namespace TestProject1.AST.Declarations;

[TestClass]
public class StructTests : ParserTestBase
{
    [TestMethod]
    public void Simple_Struct_Should_Pass()
    {
        var src = "struct Point { let X : i32; let Y : i32; }";
        var result = ParseAndGetNodes(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    [TestMethod]
    public void Struct_With_Values_Should_Pass()
    {
        var src = "struct Point { let X : i32 = 24; let Y : i32 = 42; }";
        var result = ParseAndGetNodes(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    [TestMethod]
    public void Struct_With_Mutable_Values_Should_Pass()
    {
        var src = "struct Point { let mut X : i32 = 24; let mut Y : i32 = 42; }";
        var result = ParseAndGetNodes(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    [TestMethod]
    public void Struct_With_Modifiers_Should_Pass()
    {
        var src = "protected abstract struct Component { }";
        var result = ParseAndGetNodes(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    [TestMethod]
    public void Struct_With_Primary_Constructor_Should_Pass()
    {
        var src = "struct Point(x : i32) { }";
        var result = ParseAndGetNodes(src);
        var declaration = (StructDeclaration)result.nodes.First();

        Assert.AreEqual(0, result.errors.Count);
        Assert.AreEqual("x", declaration.PrimaryParameters.Single().Name);
    }

    // A type without members needs no braces: a semicolon ends it.
    [TestMethod]
    public void Struct_Without_Body_May_End_With_Semicolon()
    {
        var result = ParseAndGetNodes("struct Vec(x : i32);");
        var declaration = (StructDeclaration)result.nodes.First();

        Assert.AreEqual(0, result.errors.Count);
        Assert.AreEqual("Vec", declaration.Name);
        Assert.AreEqual(0, declaration.Children.Count);
    }
}