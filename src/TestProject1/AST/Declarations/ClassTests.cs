using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST.Declarations;

namespace TestProject1.AST.Declarations;

[TestClass]
public class ClassTests : ParserTestBase
{
    [TestMethod]
    public void Simple_Class_Should_Pass()
    {
        var src = "class Point { let X : i32; let Y : i32; }";
        var result = ParseAndGetNodes(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    [TestMethod]
    public void Class_With_Inheritance_Should_Pass()
    {
        var src = "class Point : IHello, IWorld { let X : i32; let Y : i32; }";
        var result = ParseAndGetNodes(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    // A primary constructor is written after the type's name, like C#'s. `mut` marks the parameter whose property is
    // writable.
    [TestMethod]
    public void Class_With_Primary_Constructor_Should_Pass()
    {
        var src = "class Point(x : i32, mut y : i32) { }";
        var result = ParseAndGetNodes(src);
        var declaration = (ClassDeclaration)result.nodes.First();

        Assert.AreEqual(0, result.errors.Count);
        Assert.AreEqual(2, declaration.PrimaryParameters.Count);
        Assert.AreEqual("x", declaration.PrimaryParameters[0].Name);
        Assert.IsFalse(declaration.PrimaryParameters[0].IsMutable);
        Assert.IsTrue(declaration.PrimaryParameters[1].IsMutable);
    }

    // A type without members needs no braces: a semicolon ends it.
    [TestMethod]
    public void Class_Without_Body_May_End_With_Semicolon()
    {
        var result = ParseAndGetNodes("class Point(x : i32);");
        var declaration = (ClassDeclaration)result.nodes.First();

        Assert.AreEqual(0, result.errors.Count);
        Assert.AreEqual("Point", declaration.Name);
        Assert.AreEqual(1, declaration.PrimaryParameters.Count);
        Assert.AreEqual(0, declaration.Children.Count);
    }

    // Without either, the declaration is broken - the semicolon is not optional for a type without members.
    [TestMethod]
    public void Class_Without_Body_Needs_A_Terminator()
    {
        var result = ParseAndGetNodes("class Point");

        Assert.AreNotEqual(0, result.errors.Count);
    }
}