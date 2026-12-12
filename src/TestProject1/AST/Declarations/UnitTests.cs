using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST.Declarations;

namespace TestProject1.AST.Declarations;

[TestClass]
public class UnitTests : ParserTestBase
{
    [TestMethod]
    public void Declaration_Should_Pass()
    {
        var (node, errors) = ParseAndGetNode("unit liter;");

        Assert.AreEqual(0, errors.Count);
        Assert.IsInstanceOfType<UnitDeclaration>(node);
        Assert.AreEqual("liter", ((UnitDeclaration)node).Name);
    }
}