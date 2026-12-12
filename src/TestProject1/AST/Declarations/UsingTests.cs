using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;

namespace TestProject1.AST.Declarations;

[TestClass]
public class UsingTests : ParserTestBase
{
    [TestMethod]
    public void IntUsing_Should_Pass()
    {
        var src = "using int as i32;";
        var result = ParseAndGetNode(src);
        var alias = (TypeAliasDeclaration)result.nodes;

        Assert.AreEqual(0, result.errors.Count);

        Assert.AreEqual("int", alias.Name.Name);
        Assert.AreEqual("i32", ((Identifier)alias.Type).Name);
    }
}