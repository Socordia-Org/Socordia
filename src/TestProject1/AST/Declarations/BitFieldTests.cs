using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace TestProject1.AST.Declarations;

[TestClass]
public class BitFieldTests : ParserTestBase
{
    [TestMethod]
    public void Simple_BitField_Should_Pass()
    {
        var src = "bitfield Flags { DivideByZero = 0, IsNull = 1 }";
        var result = ParseAndGetNode(src);

        Assert.AreEqual(0, result.errors.Count);
    }

    [TestMethod]
    public void BitField_Trailling_Comma_Should_Fail()
    {
        var src = "bitfield Flags { DivideByZero = 0, IsNull = 1, }";
        var result = ParseAndGetNode(src);

        Assert.AreEqual(1, result.errors.Count);
    }

    [TestMethod]
    public void BitField_With_Expression_Should_Fail()
    {
        var src = "bitfield Flags { DivideByZero = 0 + 1, IsNull = 1 }";
        var result = ParseAndGetNode(src);
        var node = result.nodes;

        Assert.AreEqual(1, result.errors.Count);
    }
}